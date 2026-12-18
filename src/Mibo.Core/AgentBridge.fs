namespace Mibo.Elmish

open System
open System.Buffers
open System.Collections.Concurrent
open System.Collections.Generic
open System.Diagnostics
open System.Globalization
open System.IO
open System.Net
open System.Net.Sockets
open System.Numerics
open System.Security.Cryptography
open System.Text
open System.Text.Json
open System.Threading
open System.Threading.Channels
open System.Threading.Tasks
open Mibo.Diagnostics
open Mibo.Input

/// <summary>Severity of a message from the optional localhost agent bridge.</summary>
[<Struct>]
[<RequireQualifiedAccess>]
type AgentLogLevel =
  | Info
  | Warning
  | Error
  | Debug

/// <summary>Options for the optional localhost agent bridge.</summary>
type AgentOptions = {
  Port: int voption
  StartPaused: bool
  ScreenshotRoot: string voption
  MaxPendingInputs: int
  DriverLeaseSeconds: int
  Verbose: bool
  Log: (AgentLogLevel -> string -> unit) voption
}

/// <summary>Default values and helpers for agent bridge options.</summary>
module AgentOptions =
  /// <summary>Default agent bridge options.</summary>
  let defaults: AgentOptions = {
    Port = ValueNone
    StartPaused = false
    ScreenshotRoot = ValueNone
    MaxPendingInputs = 256
    DriverLeaseSeconds = 30
    Verbose = false
    Log = ValueNone
  }

/// <summary>Program-level agent bridge configuration.</summary>
type AgentConfig = {
  Options: AgentOptions
  RequireFlag: bool
}

/// <summary>Resolved startup state for the agent bridge.</summary>
type internal AgentStartup = { Options: AgentOptions; Hidden: bool }

/// <summary>Resolves command-line flags and environment variables for the agent bridge.</summary>
module internal AgentStartup =
  let private truthy(value: string) =
    let trimmed = value.Trim()
    trimmed = "1" || trimmed.Equals("true", StringComparison.OrdinalIgnoreCase)

  let private envValue (getEnv: string -> string option) name =
    match getEnv name with
    | Some value when not(String.IsNullOrWhiteSpace value) -> Some value
    | _ -> None

  let private parsePort (source: string) (text: string) =
    match
      Int32.TryParse(
        text.Trim(),
        NumberStyles.None,
        CultureInfo.InvariantCulture
      )
    with
    | true, port when port >= 0 && port <= 65535 -> port
    | _ ->
      raise(
        ArgumentException(
          $"Invalid {source} value '{text}'. Use an integer from 0 to 65535."
        )
      )

  /// <summary>Resolves activation from explicit arguments and an environment lookup.</summary>
  let resolveWith
    (args: string[])
    (getEnv: string -> string option)
    (config: AgentConfig voption)
    : AgentStartup voption =
    match config with
    | ValueNone -> ValueNone
    | ValueSome config when not config.RequireFlag ->
      ValueSome {
        Options = config.Options
        Hidden = false
      }
    | ValueSome config ->
      let hasArg name =
        args
        |> Array.exists(fun arg ->
          String.Equals(arg, name, StringComparison.Ordinal))

      let boolFromArgs name =
        let prefix = name + "="
        let mutable result = None

        for arg in args do
          if String.Equals(arg, name, StringComparison.Ordinal) then
            result <- Some true
          elif arg.StartsWith(prefix, StringComparison.Ordinal) then
            result <- Some(truthy(arg.Substring(prefix.Length)))

        result

      let portFromArgs =
        let mutable result = None
        let mutable index = 0

        while index < args.Length do
          let arg = args[index]

          if String.Equals(arg, "--agent-port", StringComparison.Ordinal) then
            if index + 1 >= args.Length then
              raise(ArgumentException "Missing value for --agent-port.")
            else
              result <- Some(parsePort "--agent-port" args[index + 1])
              index <- index + 1
          elif arg.StartsWith("--agent-port=", StringComparison.Ordinal) then
            result <-
              Some(
                parsePort "--agent-port" (arg.Substring("--agent-port=".Length))
              )

          index <- index + 1

        result

      let active =
        hasArg "--agent"
        || (match envValue getEnv "MIBO_AGENT" with
            | Some value -> truthy value
            | None -> false)

      if not active then
        ValueNone
      else
        let port =
          match portFromArgs with
          | Some port -> ValueSome port
          | None ->
            match envValue getEnv "MIBO_AGENT_PORT" with
            | Some value -> ValueSome(parsePort "MIBO_AGENT_PORT" value)
            | None -> config.Options.Port

        let boolOption flag envName fallback =
          match boolFromArgs flag with
          | Some value -> value
          | None ->
            match envValue getEnv envName with
            | Some value -> truthy value
            | None -> fallback

        let paused =
          boolOption
            "--agent-paused"
            "MIBO_AGENT_PAUSED"
            config.Options.StartPaused

        let verbose =
          boolOption
            "--agent-verbose"
            "MIBO_AGENT_VERBOSE"
            config.Options.Verbose

        let hidden =
          match boolFromArgs "--agent-hidden" with
          | Some value -> value
          | None ->
            match envValue getEnv "MIBO_AGENT_HIDDEN" with
            | Some value -> truthy value
            | None -> false

        let options = {
          config.Options with
              Port = port
              StartPaused = paused
              Verbose = verbose
        }

        ValueSome { Options = options; Hidden = hidden }

  /// <summary>Resolves activation from process arguments and environment variables.</summary>
  let resolve(config: AgentConfig voption) : AgentStartup voption =
    resolveWith
      (Environment.GetCommandLineArgs())
      (fun name -> Environment.GetEnvironmentVariable name |> Option.ofObj)
      config

/// <summary>Result of one completed host step request.</summary>
type internal AgentStepResult = {
  Frame: int64
  StepsExecuted: int
  ShouldQuit: bool
  TotalTimeMs: float
  Paused: bool
}

/// <summary>Completion of a pending step request.</summary>
type internal AgentStepReply =
  | StepOk of AgentStepResult
  | StepError of string

/// <summary>One pending host step request from <c>POST /step</c>.</summary>
[<AllowNullLiteral>]
[<Sealed>]
type internal StepRequest(id: int64, frames: int, dt: TimeSpan, isAsync: bool) =
  let completion =
    TaskCompletionSource<AgentStepReply>(
      TaskCreationOptions.RunContinuationsAsynchronously
    )

  let mutable claimed = 0

  member _.Id = id
  member _.Frames = frames
  member _.Dt = dt
  member _.IsAsync = isAsync
  member _.TryComplete() = Interlocked.Exchange(&claimed, 1) = 0
  member _.Completion = completion

/// <summary>Control messages drained by the game thread.</summary>
type internal AgentControlMsg =
  | Pause
  | Resume
  | Step of StepRequest

/// <summary>Completion of a pending screenshot request.</summary>
type internal ScreenshotReply =
  | ScreenshotOk of
    png: byte[] *
    width: int *
    height: int *
    frame: int64 *
    path: string voption
  | ScreenshotError of string

/// <summary>One pending screenshot request from <c>GET /screenshot</c>.</summary>
[<AllowNullLiteral>]
[<Sealed>]
type internal ScreenshotWaiter(id: int64, path: string voption, isAsync: bool) =
  let completion =
    TaskCompletionSource<ScreenshotReply>(
      TaskCreationOptions.RunContinuationsAsynchronously
    )

  let mutable claimed = 0

  member _.Id = id
  member _.Path = path
  member _.IsAsync = isAsync
  member _.TryComplete() = Interlocked.Exchange(&claimed, 1) = 0
  member _.IsCompleted = Volatile.Read(&claimed) <> 0
  member _.Completion = completion

// ---------------------------------------------------------------------------
// Compile-time private helpers
// ---------------------------------------------------------------------------

type private AgentEvent =
  | StepCompleted of id: int64 * result: AgentStepResult
  | StepFailed of id: int64 * code: string * message: string
  | ScreenshotCompleted of
    id: int64 *
    path: string voption *
    frame: int64 *
    width: int *
    height: int
  | ScreenshotFailed of id: int64 * message: string
  | Crash of message: string

type private SseSubscriber = {
  Id: int
  Channel: Channel<AgentEvent>
  Done: TaskCompletionSource<unit>
}

module private FrameStatsCompare =
  let private optFloatEqual (a: float32 voption) (b: float32 voption) =
    match a, b with
    | ValueNone, ValueNone -> true
    | ValueSome x, ValueSome y -> x = y
    | _ -> false

  let private optInt64Equal (a: int64 voption) (b: int64 voption) =
    match a, b with
    | ValueNone, ValueNone -> true
    | ValueSome x, ValueSome y -> x = y
    | _ -> false

  let equal (a: FrameStats) (b: FrameStats) =
    a.FramesPerSecond = b.FramesPerSecond
    && optFloatEqual a.DrawsPerSecond b.DrawsPerSecond
    && a.SimStepsPerSecond = b.SimStepsPerSecond
    && a.FrameMs = b.FrameMs
    && a.WorstFrameMs = b.WorstFrameMs
    && a.UpdateMs = b.UpdateMs
    && optFloatEqual a.DrawMs b.DrawMs
    && a.AllocatedBytes = b.AllocatedBytes
    && a.Gen0Collections = b.Gen0Collections
    && a.Gen1Collections = b.Gen1Collections
    && a.Gen2Collections = b.Gen2Collections
    && a.SlowFrames = b.SlowFrames
    && a.TotalFrames = b.TotalFrames
    && optInt64Equal a.GpuDrawCalls b.GpuDrawCalls
    && optInt64Equal a.GpuPrimitives b.GpuPrimitives
    && optInt64Equal a.GpuTextureBinds b.GpuTextureBinds

module private AgentPaths =
  let private pathComparison =
    if OperatingSystem.IsWindows() then
      StringComparison.OrdinalIgnoreCase
    else
      StringComparison.Ordinal

  let private isReparse(path: string) =
    try
      File.GetAttributes(path).HasFlag FileAttributes.ReparsePoint
    with _ ->
      false

  let private reservedDeviceNames =
    let names = HashSet<string>(StringComparer.OrdinalIgnoreCase)

    for name in [ "CON"; "PRN"; "AUX"; "NUL" ] do
      names.Add name |> ignore

    for index in 1..9 do
      names.Add($"COM{index}") |> ignore
      names.Add($"LPT{index}") |> ignore

    names

  let private rootPrefix(root: string) =
    if root.EndsWith(string Path.DirectorySeparatorChar) then
      root
    else
      root + string Path.DirectorySeparatorChar

  /// <summary>Validates a simple relative screenshot path and returns its canonical full path.</summary>
  let validate (root: string) (raw: string) : Result<string, string> =
    if String.IsNullOrEmpty raw then
      Error "The screenshot path must not be empty."
    elif raw.Length > 240 then
      Error "The screenshot path is too long."
    elif raw.Contains '\\' then
      Error "The screenshot path must use forward slashes."
    elif raw.Contains ':' then
      Error "The screenshot path must not contain a colon."
    elif
      raw.StartsWith("/", StringComparison.Ordinal)
      || raw.EndsWith("/", StringComparison.Ordinal)
    then
      Error "The screenshot path must be relative."
    elif Path.IsPathRooted raw then
      Error "The screenshot path must be relative."
    elif not(raw |> Seq.forall(fun c -> c >= ' ' && c <= '~')) then
      Error "The screenshot path must contain printable ASCII characters only."
    elif
      raw
      |> Seq.exists(fun c ->
        c = '"' || c = '<' || c = '>' || c = '|' || c = '?' || c = '*')
    then
      Error "The screenshot path contains an invalid character."
    else
      let segments = raw.Split([| '/' |], StringSplitOptions.None)
      let mutable error = None

      for segment in segments do
        if error.IsNone then
          if segment.Length = 0 then
            error <- Some "The screenshot path contains an empty segment."
          elif segment = "." || segment = ".." then
            error <-
              Some
                "The screenshot path must not contain dot or dot-dot segments."
          elif
            segment.EndsWith(".", StringComparison.Ordinal)
            || segment.EndsWith(" ", StringComparison.Ordinal)
          then
            error <-
              Some
                "A screenshot path segment must not end with a dot or a space."
          elif segment.Length = 0 || segment.Trim().Length = 0 then
            error <- Some "A screenshot path segment must not be blank."
          else
            let dot = segment.IndexOf '.'

            let stem =
              (if dot >= 0 then segment.Substring(0, dot) else segment).Trim()

            if reservedDeviceNames.Contains stem then
              error <- Some "The screenshot path uses a reserved device name."

      match error with
      | Some message -> Error message
      | None ->
        let last = segments[segments.Length - 1]

        if
          last.Length <= 4
          || not(last.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        then
          Error "The screenshot path must end with .png."
        elif Directory.Exists root && isReparse root then
          Error "The screenshot root must not be a reparse point."
        elif File.Exists root then
          Error "The screenshot root must be a directory."
        else
          let full =
            Path.GetFullPath(
              Path.Combine(root, raw.Replace('/', Path.DirectorySeparatorChar))
            )

          if not(full.StartsWith(rootPrefix root, pathComparison)) then
            Error "The screenshot path escapes the screenshot root."
          else
            let mutable componentError = None
            let mutable current = root

            for index = 0 to segments.Length - 2 do
              if componentError.IsNone then
                current <- Path.Combine(current, segments[index])

                if Directory.Exists current then
                  if isReparse current then
                    componentError <-
                      Some
                        "The screenshot path must not traverse a reparse point."
                elif File.Exists current then
                  componentError <-
                    Some "A screenshot path segment is not a directory."

            if componentError.IsNone && File.Exists full && isReparse full then
              componentError <-
                Some "The screenshot path must not target a reparse point."

            if componentError.IsNone && Directory.Exists full then
              componentError <-
                Some "The screenshot path must target a file name."

            match componentError with
            | Some message -> Error message
            | None -> Ok full

  /// <summary>Writes PNG bytes to a validated full path through a temporary file in the same directory.</summary>
  let writeAtomic
    (root: string)
    (full: string)
    (png: byte[])
    : Result<unit, string> =
    try
      let normalizedRoot =
        Path.TrimEndingDirectorySeparator(Path.GetFullPath root)

      let directory = Path.GetDirectoryName full

      if String.IsNullOrEmpty directory then
        Error "The screenshot path has no directory."
      elif not(full.StartsWith(rootPrefix normalizedRoot, pathComparison)) then
        Error "The screenshot path escapes the screenshot root."
      else
        let mutable safe = true
        let mutable message = ""

        if Directory.Exists normalizedRoot then
          if isReparse normalizedRoot then
            safe <- false
            message <- "The screenshot root must not be a reparse point."
        elif File.Exists normalizedRoot then
          safe <- false
          message <- "The screenshot root must be a directory."
        else
          Directory.CreateDirectory normalizedRoot |> ignore

          if isReparse normalizedRoot then
            safe <- false
            message <- "The screenshot root must not be a reparse point."

        let relativeDirectory =
          if directory.Length > normalizedRoot.Length then
            directory
              .Substring(normalizedRoot.Length)
              .TrimStart(Path.DirectorySeparatorChar)
          else
            ""

        let directorySegments =
          if String.IsNullOrEmpty relativeDirectory then
            Array.empty
          else
            relativeDirectory.Split(
              [| Path.DirectorySeparatorChar |],
              StringSplitOptions.RemoveEmptyEntries
            )

        let mutable current = normalizedRoot

        for segment in directorySegments do
          if safe then
            current <- Path.Combine(current, segment)

            if Directory.Exists current then
              if isReparse current then
                safe <- false

                message <-
                  "The screenshot path must not traverse a reparse point."
            elif File.Exists current then
              safe <- false
              message <- "A screenshot path segment is not a directory."
            else
              Directory.CreateDirectory current |> ignore

              if isReparse current then
                safe <- false

                message <-
                  "The screenshot path must not traverse a reparse point."

        if not safe then
          Error message
        elif File.Exists full && isReparse full then
          Error "The screenshot path must not target a reparse point."
        elif Directory.Exists full then
          Error "The screenshot path must target a file name."
        else
          let parent = Path.GetDirectoryName full

          let temporary =
            Path.Combine(
              parent,
              $".{Path.GetFileName full}.{Guid.NewGuid():N}.tmp"
            )

          try
            File.WriteAllBytes(temporary, png)
            File.Move(temporary, full, true)
            Ok()
          with _ ->
            (try
              if File.Exists temporary then
                File.Delete temporary
             with _ ->
               ())

            Error "The screenshot file could not be written."
    with ex ->
      Error ex.Message

module private AgentJson =
  let bytes(write: Utf8JsonWriter -> unit) : byte[] =
    let buffer = ArrayBufferWriter<byte>()
    let writer = new Utf8JsonWriter(buffer, JsonWriterOptions())

    try
      write writer
      writer.Flush()
    finally
      writer.Dispose()

    buffer.WrittenSpan.ToArray()

  let writeOkFields(writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteEndObject()

  let okBytes() = bytes writeOkFields

  let writeErrorFields
    (writer: Utf8JsonWriter)
    (code: string)
    (message: string)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", false)
    writer.WriteString("error", code)
    writer.WriteString("message", message)
    writer.WriteEndObject()

  let errorBytes (code: string) (message: string) =
    bytes(fun writer -> writeErrorFields writer code message)

  let private writeFloat
    (writer: Utf8JsonWriter)
    (name: string)
    (value: float32)
    =
    writer.WritePropertyName name

    if Single.IsFinite value then
      writer.WriteNumberValue(value: float32)
    else
      writer.WriteNullValue()

  let private writeOptionalFloat
    (writer: Utf8JsonWriter)
    (name: string)
    (value: float32 voption)
    =
    match value with
    | ValueSome v -> writeFloat writer name v
    | ValueNone ->
      writer.WritePropertyName name
      writer.WriteNullValue()

  let private writeOptionalInt64
    (writer: Utf8JsonWriter)
    (name: string)
    (value: int64 voption)
    =
    writer.WritePropertyName name

    match value with
    | ValueSome v -> writer.WriteNumberValue(v: int64)
    | ValueNone -> writer.WriteNullValue()

  let private writeProfiler (writer: Utf8JsonWriter) (stats: FrameStats) =
    writer.WriteStartObject()
    writeFloat writer "framesPerSecond" stats.FramesPerSecond
    writeOptionalFloat writer "drawsPerSecond" stats.DrawsPerSecond
    writeFloat writer "simStepsPerSecond" stats.SimStepsPerSecond
    writeFloat writer "frameMs" stats.FrameMs
    writeFloat writer "worstFrameMs" stats.WorstFrameMs
    writeFloat writer "updateMs" stats.UpdateMs
    writeOptionalFloat writer "drawMs" stats.DrawMs
    writer.WriteNumber("allocatedBytes", stats.AllocatedBytes)
    writer.WriteNumber("gen0Collections", stats.Gen0Collections)
    writer.WriteNumber("gen1Collections", stats.Gen1Collections)
    writer.WriteNumber("gen2Collections", stats.Gen2Collections)
    writer.WriteNumber("slowFrames", stats.SlowFrames)
    writer.WriteNumber("totalFrames", stats.TotalFrames)
    writeOptionalInt64 writer "gpuDrawCalls" stats.GpuDrawCalls
    writeOptionalInt64 writer "gpuPrimitives" stats.GpuPrimitives
    writeOptionalInt64 writer "gpuTextureBinds" stats.GpuTextureBinds
    writer.WriteEndObject()

  let writeStats
    (writer: Utf8JsonWriter)
    (frame: int64)
    (totalTimeMs: float)
    (paused: bool)
    (width: int)
    (height: int)
    (stepInFlight: bool)
    (profiler: FrameStats voption)
    =
    writer.WriteStartObject()
    writer.WriteNumber("frame", frame)
    writer.WriteNumber("totalTimeMs", totalTimeMs)
    writer.WriteBoolean("paused", paused)
    writer.WriteNumber("width", width)
    writer.WriteNumber("height", height)
    writer.WriteBoolean("stepInFlight", stepInFlight)
    writer.WritePropertyName "profiler"

    match profiler with
    | ValueSome stats -> writeProfiler writer stats
    | ValueNone -> writer.WriteNullValue()

    writer.WriteEndObject()

  let writeStepResult
    (writer: Utf8JsonWriter)
    (id: int64)
    (result: AgentStepResult)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteNumber("id", id)
    writer.WriteNumber("frame", result.Frame)
    writer.WriteNumber("stepsExecuted", result.StepsExecuted)
    writer.WriteBoolean("shouldQuit", result.ShouldQuit)
    writer.WriteNumber("totalTimeMs", result.TotalTimeMs)
    writer.WriteBoolean("paused", result.Paused)
    writer.WriteEndObject()

  let writeScreenshotEvent
    (writer: Utf8JsonWriter)
    (id: int64)
    (path: string voption)
    (frame: int64)
    (width: int)
    (height: int)
    =
    writer.WriteStartObject()
    writer.WriteNumber("id", id)

    match path with
    | ValueSome value -> writer.WriteString("path", value)
    | ValueNone -> writer.WriteNull("path")

    writer.WriteNumber("frame", frame)
    writer.WriteNumber("width", width)
    writer.WriteNumber("height", height)
    writer.WriteEndObject()

  let writeScreenshotResult
    (writer: Utf8JsonWriter)
    (id: int64)
    (path: string)
    (frame: int64)
    (width: int)
    (height: int)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteNumber("id", id)
    writer.WriteString("path", path)
    writer.WriteNumber("frame", frame)
    writer.WriteNumber("width", width)
    writer.WriteNumber("height", height)
    writer.WriteEndObject()

  let writeDriver
    (writer: Utf8JsonWriter)
    (driverToken: string)
    (ttlSeconds: int)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteString("driverToken", driverToken)
    writer.WriteNumber("ttlSeconds", ttlSeconds)
    writer.WriteEndObject()

module private AgentEvents =
  let format(event: AgentEvent) : string =
    let eventName, json =
      match event with
      | StepCompleted(id, result) ->
        "step",
        AgentJson.bytes(fun writer ->
          AgentJson.writeStepResult writer id result)
      | StepFailed(id, code, message) ->
        "step",
        AgentJson.bytes(fun writer ->
          writer.WriteStartObject()
          writer.WriteNumber("id", id)
          writer.WriteBoolean("ok", false)
          writer.WriteString("error", code)
          writer.WriteString("message", message)
          writer.WriteEndObject())
      | ScreenshotCompleted(id, path, frame, width, height) ->
        "screenshot",
        AgentJson.bytes(fun writer ->
          AgentJson.writeScreenshotEvent writer id path frame width height)
      | ScreenshotFailed(id, message) ->
        "screenshot",
        AgentJson.bytes(fun writer ->
          writer.WriteStartObject()
          writer.WriteNumber("id", id)
          writer.WriteBoolean("ok", false)
          writer.WriteString("error", "screenshot_failed")
          writer.WriteString("message", message)
          writer.WriteEndObject())
      | Crash message ->
        "crash",
        AgentJson.bytes(fun writer ->
          writer.WriteStartObject()
          writer.WriteString("message", message)
          writer.WriteEndObject())

    let data = Encoding.UTF8.GetString json
    $"event: {eventName}\ndata: {data}\n\n"

module private AgentQuery =
  let private hexValue(c: char) =
    if c >= '0' && c <= '9' then int c - int '0'
    elif c >= 'a' && c <= 'f' then int c - int 'a' + 10
    elif c >= 'A' && c <= 'F' then int c - int 'A' + 10
    else -1

  let private decode(text: string) : string option =
    let bytes = ResizeArray<byte>(text.Length)
    let mutable valid = true
    let mutable index = 0

    while valid && index < text.Length do
      let c = text[index]

      if c = '%' then
        if index + 2 >= text.Length then
          valid <- false
        else
          let high = hexValue text[index + 1]
          let low = hexValue text[index + 2]

          if high < 0 || low < 0 then
            valid <- false
          else
            bytes.Add(byte((high <<< 4) ||| low))
            index <- index + 3
      elif c = '+' then
        bytes.Add(byte ' ')
        index <- index + 1
      elif int c < 128 then
        bytes.Add(byte c)
        index <- index + 1
      elif not(Char.IsSurrogate c) then
        bytes.AddRange(Encoding.UTF8.GetBytes(string c))
        index <- index + 1
      else
        valid <- false

    if not valid then
      None
    else
      try
        Some(Encoding.UTF8.GetString(bytes.ToArray()))
      with _ ->
        None

  /// <summary>Parses a raw query string (without the leading question mark).</summary>
  let parse(rawQuery: string) : Result<Dictionary<string, string>, string> =
    let values = Dictionary<string, string>(StringComparer.Ordinal)

    if String.IsNullOrEmpty rawQuery then
      Ok values
    else
      let mutable error = None

      for pair in rawQuery.Split('&') do
        if error.IsNone && pair.Length > 0 then
          let separator = pair.IndexOf '='

          let rawKey, rawValue =
            if separator >= 0 then
              pair.Substring(0, separator), pair.Substring(separator + 1)
            else
              pair, ""

          match decode rawKey, decode rawValue with
          | Some key, Some value when key.Length > 0 ->
            if values.ContainsKey key then
              error <- Some $"Duplicate query parameter '{key}'."
            else
              values[key] <- value
          | _ -> error <- Some "The query string has invalid encoding."

      match error with
      | Some message -> Error message
      | None -> Ok values

module private AgentHttp =
  type HttpError = {
    Status: int
    Code: string
    Message: string
  }

  type HeaderReadError =
    | NoRequest
    | TooLarge
    | TimedOut
    | Incomplete
    | Malformed
    | Canceled

  type HeaderBlock = { Bytes: byte[]; Extra: byte[] }

  type RequestHead = {
    Method: string
    Target: string
    Path: string
    Query: string
    Headers: Dictionary<string, string>
    ContentLength: int
    ExpectContinue: bool
  }

  let private error status code message = {
    Status = status
    Code = code
    Message = message
  }

  let private isTokenChar(c: char) =
    (c >= 'a' && c <= 'z')
    || (c >= 'A' && c <= 'Z')
    || (c >= '0' && c <= '9')
    || match c with
       | '!'
       | '#'
       | '$'
       | '%'
       | '&'
       | '\''
       | '*'
       | '+'
       | '-'
       | '.'
       | '^'
       | '_'
       | '`'
       | '|'
       | '~' -> true
       | _ -> false

  let private parseRequestLine
    (line: string)
    : Result<string * string * string * string, HttpError> =
    let first = line.IndexOf ' '

    if first <= 0 then
      Error(error 400 "bad_request" "Malformed request line.")
    else
      let second = line.IndexOf(' ', first + 1)

      if second <= first + 1 then
        Error(error 400 "bad_request" "Malformed request line.")
      else
        let methodName = line.Substring(0, first)
        let target = line.Substring(first + 1, second - first - 1)
        let version = line.Substring(second + 1)

        if not(methodName |> Seq.forall isTokenChar) then
          Error(error 400 "bad_request" "Invalid request method.")
        elif version <> "HTTP/1.1" then
          Error(
            error 400 "unsupported_http_version" "Only HTTP/1.1 is supported."
          )
        elif target.Length = 0 || target[0] <> '/' then
          Error(
            error
              400
              "bad_request"
              "Only origin-form request targets are supported."
          )
        elif target.IndexOf '#' >= 0 then
          Error(
            error
              400
              "bad_request"
              "Request targets must not contain a fragment."
          )
        elif not(target |> Seq.forall(fun c -> c >= '!' && c <= '~')) then
          Error(error 400 "bad_request" "Invalid request target.")
        else
          let question = target.IndexOf '?'

          let path =
            if question >= 0 then
              target.Substring(0, question)
            else
              target

          let query =
            if question >= 0 then target.Substring(question + 1) else ""

          Ok(methodName, target, path, query)

  let parseHead(bytes: byte[]) : Result<RequestHead, HttpError> =
    let mutable framingError = None
    let mutable index = 0

    while framingError.IsNone && index < bytes.Length do
      let b = bytes[index]

      if b = 13uy then
        if index + 1 >= bytes.Length || bytes[index + 1] <> 10uy then
          framingError <- Some "Bare carriage return is not allowed."
        else
          index <- index + 2
      elif b = 10uy then
        framingError <- Some "Bare line feed is not allowed."
      elif (b < 32uy && b <> 9uy) || b = 127uy || b > 126uy then
        framingError <-
          Some "Request headers must contain printable ASCII characters."
      else
        index <- index + 1

    match framingError with
    | Some message -> Error(error 400 "bad_request" message)
    | None ->
      let text = Encoding.ASCII.GetString bytes

      let lines = text.Split([| "\r\n" |], StringSplitOptions.None)

      if lines.Length < 3 then
        Error(error 400 "bad_request" "Malformed request headers.")
      else
        match parseRequestLine lines[0] with
        | Error err -> Error err
        | Ok(methodName, target, path, query) ->
          let headers =
            Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

          let mutable headerError: HttpError option = None
          let mutable lineIndex = 1
          let mutable finished = false

          while headerError.IsNone && not finished && lineIndex < lines.Length do
            let line = lines[lineIndex]

            if line.Length = 0 then
              finished <- true
            elif line[0] = ' ' || line[0] = '\t' then
              headerError <-
                Some(
                  error
                    400
                    "bad_request"
                    "Folded header lines are not supported."
                )
            else
              let colon = line.IndexOf ':'

              if colon <= 0 then
                headerError <-
                  Some(error 400 "bad_request" "Malformed header line.")
              else
                let name = line.Substring(0, colon)

                let value = line.Substring(colon + 1).Trim([| ' '; '\t' |])

                if not(name |> Seq.forall isTokenChar) then
                  headerError <-
                    Some(error 400 "bad_request" "Invalid header name.")
                elif headers.ContainsKey name then
                  if
                    name.Equals("Host", StringComparison.OrdinalIgnoreCase)
                  then
                    headerError <-
                      Some(error 403 "forbidden" "Duplicate Host header.")
                  elif
                    name.Equals("Origin", StringComparison.OrdinalIgnoreCase)
                  then
                    headerError <-
                      Some(error 403 "forbidden" "Duplicate Origin header.")
                  elif
                    name.Equals(
                      "Authorization",
                      StringComparison.OrdinalIgnoreCase
                    )
                    || name.Equals(
                      "X-Agent-Token",
                      StringComparison.OrdinalIgnoreCase
                    )
                  then
                    headerError <-
                      Some(
                        error
                          401
                          "unauthorized"
                          "Duplicate authorization header."
                      )
                  else
                    headerError <-
                      Some(
                        error 400 "bad_request" $"Duplicate header '{name}'."
                      )
                elif headers.Count >= 128 then
                  headerError <-
                    Some(error 400 "bad_request" "Too many request headers.")
                else
                  headers[name] <- value

            lineIndex <- lineIndex + 1

          if headerError.IsNone && not finished then
            headerError <-
              Some(error 400 "bad_request" "Malformed request headers.")

          match headerError with
          | Some err -> Error err
          | None ->
            if headers.ContainsKey "Transfer-Encoding" then
              Error(
                error 400 "bad_request" "Transfer-Encoding is not supported."
              )
            else
              let contentLength =
                match headers.TryGetValue "Content-Length" with
                | false, _ -> Ok 0
                | true, value ->
                  if
                    value.Length = 0
                    || not(value |> Seq.forall(fun c -> c >= '0' && c <= '9'))
                  then
                    Error(
                      error 400 "bad_request" "Invalid Content-Length header."
                    )
                  else
                    match
                      Int64.TryParse(
                        value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture
                      )
                    with
                    | true, length when length <= 65536L -> Ok(int length)
                    | true, _ ->
                      Error(
                        error
                          413
                          "payload_too_large"
                          "The request body exceeds 65536 bytes."
                      )
                    | _ ->
                      Error(
                        error
                          413
                          "payload_too_large"
                          "The request body exceeds 65536 bytes."
                      )

              match contentLength with
              | Error err -> Error err
              | Ok length ->
                let expect =
                  match headers.TryGetValue "Expect" with
                  | false, _ -> Ok false
                  | true, value ->
                    if
                      value.Equals(
                        "100-continue",
                        StringComparison.OrdinalIgnoreCase
                      )
                    then
                      Ok true
                    else
                      Error(
                        error
                          417
                          "expectation_failed"
                          "Only Expect: 100-continue is supported."
                      )

                match expect with
                | Error err -> Error err
                | Ok expectContinue ->
                  Ok {
                    Method = methodName
                    Target = target
                    Path = path
                    Query = query
                    Headers = headers
                    ContentLength = length
                    ExpectContinue = expectContinue
                  }

  let readHeaderBlock
    (stream: NetworkStream)
    (ct: CancellationToken)
    (isShuttingDown: unit -> bool)
    : Task<Result<HeaderBlock, HeaderReadError>> = task {
    let buffer = Array.zeroCreate<byte> 8192
    let mutable total = 0
    let mutable found = -1
    let mutable eof = false
    let mutable malformed = false

    try
      while found < 0 && not eof && not malformed && total < 8192 do
        let! read = stream.ReadAsync(buffer, total, 8192 - total, ct)

        if read <= 0 then
          eof <- true
        else
          total <- total + read
          let start = max 0 (total - read - 3)
          let mutable scan = start

          while found < 0 && scan + 3 < total do
            if
              buffer[scan] = 13uy
              && buffer[scan + 1] = 10uy
              && buffer[scan + 2] = 13uy
              && buffer[scan + 3] = 10uy
            then
              found <- scan + 4
            else
              scan <- scan + 1

          // Reject a bare line feed as soon as it is seen, so a client cannot
          // hold the connection open until the read deadline.
          let mutable bareCheck = max 0 (total - read - 1)

          while not malformed && bareCheck < total do
            if
              buffer[bareCheck] = 10uy
              && (bareCheck = 0 || buffer[bareCheck - 1] <> 13uy)
            then
              malformed <- true
            else
              bareCheck <- bareCheck + 1

      if malformed then
        return Error Malformed
      elif found < 0 then
        if eof then
          if total = 0 then
            return Error NoRequest
          else
            return Error Incomplete
        else
          return Error TooLarge
      else
        let headerBytes = Array.sub buffer 0 found
        let extra = Array.sub buffer found (total - found)
        return Ok { Bytes = headerBytes; Extra = extra }
    with
    | :? OperationCanceledException ->
      if isShuttingDown() then
        return Error Canceled
      else
        return Error TimedOut
    | :? IOException
    | :? SocketException
    | :? ObjectDisposedException -> return Error Canceled
  }

  let readBody
    (stream: NetworkStream)
    (client: TcpClient)
    (extra: byte[])
    (length: int)
    (ct: CancellationToken)
    (isShuttingDown: unit -> bool)
    : Task<Result<byte[], HttpError>> = task {
    try
      if extra.Length > length then
        return
          Error(error 400 "bad_request" "Pipelined requests are not supported.")
      else
        let body = Array.zeroCreate<byte> length
        Buffer.BlockCopy(extra, 0, body, 0, extra.Length)
        let mutable offset = extra.Length
        let mutable eof = false

        while offset < length && not eof do
          let! read = stream.ReadAsync(body, offset, length - offset, ct)

          if read <= 0 then eof <- true else offset <- offset + read

        if eof then
          return Error(error 400 "bad_request" "The request body ended early.")
        elif client.Available > 0 then
          return
            Error(
              error 400 "bad_request" "Pipelined requests are not supported."
            )
        else
          return Ok body
    with
    | :? OperationCanceledException ->
      if isShuttingDown() then
        return
          Error(error 503 "shutting_down" "The agent server is shutting down.")
      else
        return
          Error(
            error
              408
              "request_timeout"
              "Timed out while reading the request body."
          )
    | :? IOException
    | :? SocketException
    | :? ObjectDisposedException ->
      return Error(error 400 "bad_request" "Could not read the request body.")
  }

  let private reasonPhrase(status: int) =
    match status with
    | 200 -> "OK"
    | 202 -> "Accepted"
    | 400 -> "Bad Request"
    | 401 -> "Unauthorized"
    | 403 -> "Forbidden"
    | 404 -> "Not Found"
    | 405 -> "Method Not Allowed"
    | 408 -> "Request Timeout"
    | 409 -> "Conflict"
    | 413 -> "Payload Too Large"
    | 415 -> "Unsupported Media Type"
    | 417 -> "Expectation Failed"
    | 429 -> "Too Many Requests"
    | 500 -> "Internal Server Error"
    | 503 -> "Service Unavailable"
    | _ -> "Error"

  let buildResponse
    (status: int)
    (contentType: string)
    (extra: (string * string) list)
    (body: byte[])
    : byte[] =
    let builder = StringBuilder()

    builder
      .Append("HTTP/1.1 ")
      .Append(status)
      .Append(' ')
      .Append(reasonPhrase status)
      .Append("\r\n")
    |> ignore

    if not(String.IsNullOrEmpty contentType) then
      builder.Append("Content-Type: ").Append(contentType).Append("\r\n")
      |> ignore

    builder.Append("Content-Length: ").Append(body.Length).Append("\r\n")
    |> ignore

    builder.Append("Cache-Control: no-store\r\n") |> ignore
    builder.Append("Connection: close\r\n") |> ignore

    for name, value in extra do
      builder.Append(name).Append(": ").Append(value).Append("\r\n") |> ignore

    builder.Append("\r\n") |> ignore
    let head = Encoding.ASCII.GetBytes(builder.ToString())
    let response = Array.zeroCreate<byte>(head.Length + body.Length)
    Buffer.BlockCopy(head, 0, response, 0, head.Length)
    Buffer.BlockCopy(body, 0, response, head.Length, body.Length)
    response

  let private writeFieldNumber
    (writer: Utf8JsonWriter)
    (name: string)
    (value: float)
    =
    writer.WriteNumber(name, value)

  let private unusedWriteFieldNumber = writeFieldNumber

module private AgentInput =
  let private bind
    (continuation: 'a -> Result<'b, string>)
    (result: Result<'a, string>)
    : Result<'b, string> =
    match result with
    | Ok value -> continuation value
    | Error message -> Error message

  let private collect
    (element: JsonElement)
    : Result<Dictionary<string, JsonElement>, string> =
    if element.ValueKind <> JsonValueKind.Object then
      Error "Each input operation must be a JSON object."
    else
      let properties = Dictionary<string, JsonElement>(StringComparer.Ordinal)

      let mutable error = None

      for property in element.EnumerateObject() do
        if error.IsNone then
          if properties.ContainsKey property.Name then
            error <- Some $"Duplicate field '{property.Name}'."
          else
            properties[property.Name] <- property.Value

      match error with
      | Some message -> Error message
      | None -> Ok properties

  let private validateFields
    (properties: Dictionary<string, JsonElement>)
    (allowed: string list)
    : Result<unit, string> =
    let allowedSet = HashSet<string>(allowed, StringComparer.Ordinal)
    let mutable error = None

    for key in properties.Keys do
      if error.IsNone && not(allowedSet.Contains key) then
        error <- Some $"Unknown field '{key}'."

    match error with
    | Some message -> Error message
    | None -> Ok()

  let private getString
    (properties: Dictionary<string, JsonElement>)
    (name: string)
    : Result<string, string> =
    match properties.TryGetValue name with
    | false, _ -> Error $"Field '{name}' is required."
    | true, element ->
      if element.ValueKind = JsonValueKind.String then
        match element.GetString() with
        | null -> Error $"Field '{name}' must be a string."
        | value -> Ok value
      else
        Error $"Field '{name}' must be a string."

  let private finiteNumber (name: string) (element: JsonElement) =
    if element.ValueKind <> JsonValueKind.Number then
      Error $"Field '{name}' must be a number."
    else
      let mutable value = 0.0

      if element.TryGetDouble(&value) && Double.IsFinite value then
        let single = float32 value

        if Single.IsFinite single then
          Ok single
        else
          Error $"Field '{name}' is out of range."
      else
        Error $"Field '{name}' must be a finite number."

  let private coordinateElement (name: string) (element: JsonElement) =
    finiteNumber name element
    |> bind(fun value ->
      if abs value <= 1_000_000f then
        Ok value
      else
        Error $"Field '{name}' is outside the allowed coordinate range.")

  let private requiredCoordinate
    (properties: Dictionary<string, JsonElement>)
    (name: string)
    =
    match properties.TryGetValue name with
    | false, _ -> Error $"Field '{name}' is required."
    | true, element -> coordinateElement name element

  let private optionalCoordinate
    (properties: Dictionary<string, JsonElement>)
    (name: string)
    =
    match properties.TryGetValue name with
    | false, _ -> Ok ValueNone
    | true, element ->
      coordinateElement name element |> bind(fun value -> Ok(ValueSome value))

  let private getSlot(properties: Dictionary<string, JsonElement>) =
    match properties.TryGetValue "slot" with
    | false, _ -> Error "Field 'slot' is required."
    | true, element ->
      if element.ValueKind <> JsonValueKind.Number then
        Error "Field 'slot' must be an integer from 0 to 3."
      else
        let mutable slot = 0

        if element.TryGetInt32(&slot) && slot >= 0 && slot <= 3 then
          Ok slot
        else
          Error "Field 'slot' must be an integer from 0 to 3."

  let private getKey(properties: Dictionary<string, JsonElement>) =
    getString properties "key"
    |> bind(fun name ->
      match KeyCode.tryParse name with
      | ValueSome key -> Ok key
      | ValueNone -> Error $"Unknown key name '{name}'.")

  let private getMouseButton(properties: Dictionary<string, JsonElement>) =
    getString properties "button"
    |> bind(fun name ->
      match MouseButtonCode.tryParse name with
      | ValueSome button -> Ok button
      | ValueNone -> Error $"Unknown mouse button name '{name}'.")

  let private getGamepadButton(properties: Dictionary<string, JsonElement>) =
    getString properties "button"
    |> bind(fun name ->
      match GamepadButtonCode.tryParse name with
      | ValueSome button -> Ok button
      | ValueNone -> Error $"Unknown gamepad button name '{name}'.")

  let private optionalAnalog
    (properties: Dictionary<string, JsonElement>)
    (name: string)
    (minimum: float32)
    (maximum: float32)
    =
    match properties.TryGetValue name with
    | false, _ -> Ok 0f
    | true, element ->
      finiteNumber name element
      |> bind(fun value ->
        if value >= minimum && value <= maximum then
          Ok value
        else
          Error $"Field '{name}' must be between {minimum} and {maximum}.")

  let private parseOp(element: JsonElement) : Result<InputOverlayOp, string> =
    collect element
    |> bind(fun properties ->
      getString properties "type"
      |> bind(fun opType ->
        match opType with
        | "key_down" ->
          validateFields properties [ "type"; "key" ]
          |> bind(fun () ->
            getKey properties
            |> bind(fun key -> Ok(InputOverlayOp.KeyDown key)))
        | "key_up" ->
          validateFields properties [ "type"; "key" ]
          |> bind(fun () ->
            getKey properties
            |> bind(fun key -> Ok(InputOverlayOp.KeyUp key)))
        | "key_tap" ->
          validateFields properties [ "type"; "key" ]
          |> bind(fun () ->
            getKey properties
            |> bind(fun key -> Ok(InputOverlayOp.KeyTap key)))
        | "mouse_move" ->
          validateFields properties [ "type"; "x"; "y" ]
          |> bind(fun () ->
            requiredCoordinate properties "x"
            |> bind(fun x ->
              requiredCoordinate properties "y"
              |> bind(fun y -> Ok(InputOverlayOp.MouseMove(x, y)))))
        | "mouse_down" ->
          validateFields properties [ "type"; "button" ]
          |> bind(fun () ->
            getMouseButton properties
            |> bind(fun button -> Ok(InputOverlayOp.MouseDown button)))
        | "mouse_up" ->
          validateFields properties [ "type"; "button" ]
          |> bind(fun () ->
            getMouseButton properties
            |> bind(fun button -> Ok(InputOverlayOp.MouseUp button)))
        | "mouse_click" ->
          validateFields properties [ "type"; "button"; "x"; "y" ]
          |> bind(fun () ->
            getMouseButton properties
            |> bind(fun button ->
              optionalCoordinate properties "x"
              |> bind(fun x ->
                optionalCoordinate properties "y"
                |> bind(fun y ->
                  Ok(InputOverlayOp.MouseClick(button, x, y))))))
        | "mouse_scroll" ->
          validateFields properties [ "type"; "x"; "y" ]
          |> bind(fun () ->
            requiredCoordinate properties "x"
            |> bind(fun x ->
              requiredCoordinate properties "y"
              |> bind(fun y -> Ok(InputOverlayOp.MouseScroll(x, y)))))
        | "gamepad_down" ->
          validateFields properties [ "type"; "slot"; "button" ]
          |> bind(fun () ->
            getSlot properties
            |> bind(fun slot ->
              getGamepadButton properties
              |> bind(fun button ->
                Ok(InputOverlayOp.GamepadDown(slot, button)))))
        | "gamepad_up" ->
          validateFields properties [ "type"; "slot"; "button" ]
          |> bind(fun () ->
            getSlot properties
            |> bind(fun slot ->
              getGamepadButton properties
              |> bind(fun button ->
                Ok(InputOverlayOp.GamepadUp(slot, button)))))
        | "gamepad_axis" ->
          validateFields properties [
            "type"
            "slot"
            "leftX"
            "leftY"
            "rightX"
            "rightY"
            "leftTrigger"
            "rightTrigger"
          ]
          |> bind(fun () ->
            getSlot properties
            |> bind(fun slot ->
              optionalAnalog properties "leftX" -1f 1f
              |> bind(fun leftX ->
                optionalAnalog properties "leftY" -1f 1f
                |> bind(fun leftY ->
                  optionalAnalog properties "rightX" -1f 1f
                  |> bind(fun rightX ->
                    optionalAnalog properties "rightY" -1f 1f
                    |> bind(fun rightY ->
                      optionalAnalog properties "leftTrigger" 0f 1f
                      |> bind(fun leftTrigger ->
                        optionalAnalog properties "rightTrigger" 0f 1f
                        |> bind(fun rightTrigger ->
                          let analog: GamepadAnalog = {
                            LeftThumbstick = Vector2(leftX, leftY)
                            RightThumbstick = Vector2(rightX, rightY)
                            LeftTrigger = leftTrigger
                            RightTrigger = rightTrigger
                          }

                          Ok(InputOverlayOp.GamepadAxis(slot, analog))))))))))
        | "release_all" ->
          validateFields properties [ "type" ]
          |> bind(fun () -> Ok InputOverlayOp.ReleaseAll)
        | _ -> Error $"Unknown input type '{opType}'."))

  let parse(body: byte[]) : Result<InputOverlayOp[], string> =
    try
      use document = JsonDocument.Parse(ReadOnlyMemory<byte>(body))
      let root = document.RootElement

      if root.ValueKind = JsonValueKind.Array then
        let operations = ResizeArray<InputOverlayOp>()
        let mutable error = None
        let mutable count = 0

        for item in root.EnumerateArray() do
          if error.IsNone then
            count <- count + 1

            match parseOp item with
            | Ok operation -> operations.Add operation
            | Error message -> error <- Some message

        match error with
        | Some message -> Error message
        | None when count = 0 -> Error "The input batch must not be empty."
        | None -> Ok(operations.ToArray())
      elif root.ValueKind = JsonValueKind.Object then
        parseOp root |> bind(fun operation -> Ok [| operation |])
      else
        Error "The input body must be a JSON object or an array of objects."
    with :? JsonException ->
      Error "The request body is not valid JSON."

// ---------------------------------------------------------------------------
// AgentServer
// ---------------------------------------------------------------------------

/// <summary>Authenticated loopback HTTP and SSE server for the Mibo agent bridge.</summary>
type internal AgentServer
  (
    options: AgentOptions,
    overlay: InputOverlay voption,
    backend: string,
    runtime: string
  ) =
  let logLock = obj()

  let log (level: AgentLogLevel) (message: string) =
    lock logLock (fun () ->
      try
        match options.Log with
        | ValueSome sink -> sink level message
        | ValueNone ->
          match level with
          | AgentLogLevel.Warning
          | AgentLogLevel.Error -> Console.Error.WriteLine message
          | AgentLogLevel.Info
          | AgentLogLevel.Debug -> Console.Out.WriteLine message
      with _ ->
        ())

  let listener =
    let bind(port: int) =
      let candidate = new TcpListener(IPAddress.Loopback, port)

      try
        candidate.Start()
        candidate
      with _ ->
        (try
          candidate.Stop()
         with _ ->
           ())

        reraise()

    match options.Port with
    | ValueSome 0 -> bind 0
    | ValueSome port when port > 0 && port <= 65535 -> bind port
    | ValueSome port ->
      raise(
        ArgumentOutOfRangeException(
          "options.Port",
          $"The pinned agent port {port} is outside 0..65535."
        )
      )
    | ValueNone ->
      try
        bind 17420
      with :? SocketException ->
        bind 0

  let boundPort =
    match listener.LocalEndpoint with
    | :? IPEndPoint as endpoint -> endpoint.Port
    | _ -> 0

  let token = RandomNumberGenerator.GetHexString(32)
  let tokenBytes = Encoding.UTF8.GetBytes token
  let baseUrl = $"http://127.0.0.1:{boundPort}"

  let screenshotRoot =
    let resolved =
      match options.ScreenshotRoot with
      | ValueSome root when not(String.IsNullOrWhiteSpace root) -> root
      | _ ->
        Path.Combine(
          Path.GetTempPath(),
          "mibo-agent",
          string Environment.ProcessId
        )

    Path.TrimEndingDirectorySeparator(Path.GetFullPath resolved)

  let ttlSeconds = max 1 options.DriverLeaseSeconds
  let ttlTicks = int64(float ttlSeconds * float Stopwatch.Frequency)
  let leaseLock = obj()
  let mutable driverLease: (string * int64 * int64) option = None
  let mutable leaseGeneration = 0L

  let controlQueue = ConcurrentQueue<AgentControlMsg>()
  let shotWaiters = ConcurrentQueue<ScreenshotWaiter>()
  let mutable pendingControl = 0
  let mutable activeShotWaiters = 0
  let mutable stepInFlight = 0
  let mutable activeStep: StepRequest = Unchecked.defaultof<StepRequest>
  let mutable nextRequestId = 0L
  let mutable nextSubscriberId = 0
  let mutable nextConnectionId = 0
  let mutable quitRequested = 0
  let mutable shuttingDown = 0
  let mutable sseClosed = 0
  let mutable disposed = 0
  let mutable started = 0
  let mutable activeConnections = 0
  let mutable statFrame = 0L
  let mutable statTotalTicks = 0L
  let mutable statPaused = 0
  let mutable statWidth = 0
  let mutable statHeight = 0
  let mutable latestProfilerBox: obj = null
  let mutable latestProfilerValue: FrameStats voption = ValueNone

  let subscribers = ConcurrentDictionary<int, SseSubscriber>()
  let mutable subscriberCount = 0
  let connections = ConcurrentDictionary<int, Task>()
  let shutdownCts = new CancellationTokenSource()

  let nextId() = Interlocked.Increment(&nextRequestId)

  let tokenEquals (expected: string) (actual: string) =
    if String.IsNullOrEmpty actual then
      false
    else
      let expectedBytes = Encoding.UTF8.GetBytes expected
      let actualBytes = Encoding.UTF8.GetBytes actual

      expectedBytes.Length = actualBytes.Length
      && CryptographicOperations.FixedTimeEquals(
        expectedBytes.AsSpan(),
        actualBytes.AsSpan()
      )

  let purgeExpiredLease() =
    match driverLease with
    | Some(_, expiresAt, _) when Stopwatch.GetTimestamp() >= expiresAt ->
      driverLease <- None
      leaseGeneration <- leaseGeneration + 1L
    | _ -> ()

  let checkWriteAccess(driverToken: string option) : bool =
    lock leaseLock (fun () ->
      purgeExpiredLease()

      match driverLease with
      | None -> true
      | Some(leaseToken, _, _) ->
        match driverToken with
        | Some value -> tokenEquals leaseToken value
        | None -> false)

  let refreshWriteLease(driverToken: string option) =
    lock leaseLock (fun () ->
      purgeExpiredLease()

      match driverLease, driverToken with
      | Some(leaseToken, _, generation), Some value when
        tokenEquals leaseToken value
        ->
        driverLease <-
          Some(leaseToken, Stopwatch.GetTimestamp() + ttlTicks, generation)
      | _ -> ())

  let claimDriver(driverToken: string option) : string option =
    lock leaseLock (fun () ->
      purgeExpiredLease()

      match driverLease with
      | None ->
        let newToken = RandomNumberGenerator.GetHexString(32)
        leaseGeneration <- leaseGeneration + 1L

        driverLease <-
          Some(newToken, Stopwatch.GetTimestamp() + ttlTicks, leaseGeneration)

        Some newToken
      | Some(leaseToken, _, generation) ->
        match driverToken with
        | Some value when tokenEquals leaseToken value ->
          driverLease <-
            Some(leaseToken, Stopwatch.GetTimestamp() + ttlTicks, generation)

          Some leaseToken
        | _ -> None)

  let releaseDriver(driverToken: string option) : bool =
    lock leaseLock (fun () ->
      purgeExpiredLease()

      match driverLease with
      | None -> true
      | Some(leaseToken, _, _) ->
        match driverToken with
        | Some value when tokenEquals leaseToken value ->
          driverLease <- None
          leaseGeneration <- leaseGeneration + 1L
          true
        | _ -> false)

  let enqueueControl(message: AgentControlMsg) : bool =
    let mutable reserved = false
    let mutable retry = true

    while retry do
      let current = Volatile.Read(&pendingControl)

      if current >= 64 then
        retry <- false
      elif
        Interlocked.CompareExchange(&pendingControl, current + 1, current) =
          current
      then
        controlQueue.Enqueue message
        reserved <- true
        retry <- false

    reserved

  let publishEvent(event: AgentEvent) =
    if not subscribers.IsEmpty then
      for entry in subscribers do
        entry.Value.Channel.Writer.TryWrite event |> ignore

  let publishScreenshot
    (id: int64)
    (path: string voption)
    (frame: int64)
    (width: int)
    (height: int)
    =
    if not subscribers.IsEmpty then
      publishEvent(ScreenshotCompleted(id, path, frame, width, height))

  let knownFailureMessage(message: string) =
    match message with
    | "shutting_down"
    | "game_exited"
    | "step_in_progress" -> Some message
    | _ -> None

  let sanitizeScreenshotFailure(message: string) =
    match knownFailureMessage message with
    | Some code -> code
    | None ->
      log
        AgentLogLevel.Warning
        $"[Mibo.Agent] Screenshot request failed: {message}"

      "The screenshot request failed."

  let sanitizeStepFailure(message: string) =
    match knownFailureMessage message with
    | Some code -> code
    | None ->
      log AgentLogLevel.Warning $"[Mibo.Agent] Step request failed: {message}"
      "The step request failed."

  let completeStepCore
    (request: StepRequest)
    (frame: int64)
    (stepsExecuted: int)
    (shouldQuit: bool)
    (totalTime: TimeSpan)
    (paused: bool)
    =
    if not(isNull request) && request.TryComplete() then
      Interlocked.CompareExchange(
        &activeStep,
        Unchecked.defaultof<StepRequest>,
        request
      )
      |> ignore

      Volatile.Write(&stepInFlight, 0)

      let result: AgentStepResult = {
        Frame = frame
        StepsExecuted = stepsExecuted
        ShouldQuit = shouldQuit
        TotalTimeMs = totalTime.TotalMilliseconds
        Paused = paused
      }

      if not subscribers.IsEmpty then
        publishEvent(StepCompleted(request.Id, result))

      request.Completion.TrySetResult(StepOk result) |> ignore

  let failStepCore (request: StepRequest) (message: string) =
    if not(isNull request) && request.TryComplete() then
      Interlocked.CompareExchange(
        &activeStep,
        Unchecked.defaultof<StepRequest>,
        request
      )
      |> ignore

      Volatile.Write(&stepInFlight, 0)
      let sanitized = sanitizeStepFailure message

      if not subscribers.IsEmpty then
        let code =
          match sanitized with
          | "shutting_down"
          | "game_exited" -> "shutting_down"
          | "step_in_progress" -> "step_in_progress"
          | _ -> "step_failed"

        publishEvent(StepFailed(request.Id, code, sanitized))

      request.Completion.TrySetResult(StepError sanitized) |> ignore

  let failScreenshotsCore
    (batch: ResizeArray<ScreenshotWaiter>)
    (message: string)
    =
    let sanitized = sanitizeScreenshotFailure message

    if not(isNull batch) then
      for waiter in batch do
        if not(isNull waiter) && waiter.TryComplete() then
          Interlocked.Decrement(&activeShotWaiters) |> ignore
          waiter.Completion.TrySetResult(ScreenshotError sanitized) |> ignore

  let completeScreenshotsCore
    (batch: ResizeArray<ScreenshotWaiter>)
    (png: byte[])
    (width: int)
    (height: int)
    (frame: int64)
    =
    let image = if isNull png then Array.empty else png

    if not(isNull batch) then
      for waiter in batch do
        if not(isNull waiter) && waiter.TryComplete() then
          Interlocked.Decrement(&activeShotWaiters) |> ignore

          match waiter.Path with
          | ValueSome path ->
            let capturedPath = path

            Task.Run(fun () ->
              let written =
                try
                  AgentPaths.writeAtomic screenshotRoot capturedPath image
                with ex ->
                  Error ex.Message

              match written with
              | Ok() ->
                waiter.Completion.TrySetResult(
                  ScreenshotOk(
                    image,
                    width,
                    height,
                    frame,
                    ValueSome capturedPath
                  )
                )
                |> ignore

                publishScreenshot
                  waiter.Id
                  (ValueSome capturedPath)
                  frame
                  width
                  height
              | Error detail ->
                log
                  AgentLogLevel.Warning
                  $"[Mibo.Agent] Screenshot write failed: {detail}"

                let message = "Failed to write the screenshot file."

                waiter.Completion.TrySetResult(ScreenshotError message)
                |> ignore

                if not subscribers.IsEmpty then
                  publishEvent(ScreenshotFailed(waiter.Id, message)))
            |> ignore
          | ValueNone ->
            waiter.Completion.TrySetResult(
              ScreenshotOk(image, width, height, frame, ValueNone)
            )
            |> ignore

            publishScreenshot waiter.Id ValueNone frame width height

  let tryRegisterSse() : SseSubscriber option =
    let mutable result = None
    let mutable retry = true

    while retry do
      let current = Volatile.Read(&subscriberCount)

      if Volatile.Read(&sseClosed) <> 0 || current >= 16 then
        retry <- false
      elif
        Interlocked.CompareExchange(&subscriberCount, current + 1, current) =
          current
      then
        let id = Interlocked.Increment(&nextSubscriberId)

        let channel =
          Channel.CreateBounded<AgentEvent>(
            BoundedChannelOptions(
              64,
              FullMode = BoundedChannelFullMode.DropOldest,
              SingleReader = true,
              SingleWriter = false
            )
          )

        let subscriber = {
          Id = id
          Channel = channel
          Done =
            TaskCompletionSource<unit>(
              TaskCreationOptions.RunContinuationsAsynchronously
            )
        }

        subscribers[id] <- subscriber
        result <- Some subscriber
        retry <- false

    result

  let unregisterSse(subscriber: SseSubscriber) =
    subscribers.TryRemove subscriber.Id |> ignore
    Interlocked.Decrement(&subscriberCount) |> ignore
    subscriber.Done.TrySetResult() |> ignore

  let publishCrashAndFlushCore(message: string) =
    try
      try
        log AgentLogLevel.Error $"[Mibo.Agent] Game crashed: {message}"
      with _ ->
        ()

      Volatile.Write(&sseClosed, 1)

      let crash = Crash "The game stopped because of an unhandled error."

      let snapshot = [| for entry in subscribers -> entry.Value |]

      for subscriber in snapshot do
        subscriber.Channel.Writer.TryWrite crash |> ignore
        subscriber.Channel.Writer.TryComplete() |> ignore

      let tasks: Task[] = [|
        for subscriber in snapshot -> subscriber.Done.Task :> Task
      |]

      if tasks.Length > 0 then
        try
          Task.WaitAll(tasks, 250) |> ignore
        with _ ->
          ()
    with _ ->
      ()

  let writeSseText
    (stream: NetworkStream)
    (text: string)
    (ct: CancellationToken)
    : Task<bool> = task {
    let bytes = Encoding.UTF8.GetBytes text
    let writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct)
    writeCts.CancelAfter(10_000)

    try
      try
        do! stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
        do! stream.FlushAsync(writeCts.Token)
        return true
      finally
        writeCts.Dispose()
    with
    | :? OperationCanceledException -> return false
    | :? IOException -> return false
    | :? SocketException -> return false
    | :? ObjectDisposedException -> return false
  }

  let waitSse
    (reader: ChannelReader<AgentEvent>)
    (ct: CancellationToken)
    : Task<int> = task {
    use timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct)

    try
      timeoutCts.CancelAfter(10_000)
      let! available = reader.WaitToReadAsync(timeoutCts.Token).AsTask()

      if available then return 1 else return 0
    with :? OperationCanceledException when not(ct.IsCancellationRequested) ->
      return 2
  }

  let streamSse
    (stream: NetworkStream)
    (subscriber: SseSubscriber)
    (ct: CancellationToken)
    : Task = task {
    try
      let! connected = writeSseText stream ": connected\n\n" ct

      if connected then
        let reader = subscriber.Channel.Reader
        let mutable running = true

        while running do
          let! outcome = waitSse reader ct

          if outcome = 1 then
            let mutable event = Unchecked.defaultof<AgentEvent>
            let mutable reading = true

            while reading && reader.TryRead(&event) do
              let! sent = writeSseText stream (AgentEvents.format event) ct

              if not sent then
                reading <- false
                running <- false
          elif outcome = 2 then
            let! sent = writeSseText stream ": heartbeat\n\n" ct

            if not sent then
              running <- false
          else
            running <- false
    with
    | :? OperationCanceledException -> ()
    | :? IOException -> ()
    | :? SocketException -> ()
    | :? ObjectDisposedException -> ()
    | ex ->
      log
        AgentLogLevel.Warning
        $"[Mibo.Agent] Event stream failed: {ex.Message}"
  }

  let buildLlmsText() =
    let width = Volatile.Read(&statWidth)
    let height = Volatile.Read(&statHeight)

    let template =
      """# Mibo Agent HTTP API

Base URL: http://127.0.0.1:__PORT__
Auth header (required on every request): Authorization: Bearer <token>
Window: __WIDTH__x__HEIGHT__ (__BACKEND__, __RUNTIME__)
Screenshot root for ?path=: __SCREENSHOT_ROOT__
Maximum pending input operations: __MAX_INPUT__
Driver lease TTL in seconds: __LEASE__

## Workflow (one-shot curl)
Set H="Authorization: Bearer <token>"
1. Pause so simulation does not drift while you inspect frames:
   curl -s -H "$H" -X POST http://127.0.0.1:__PORT__/pause
2. Send player input (single object or JSON array, returns 202 immediately):
   curl -s -H "$H" -H "Content-Type: application/json" -X POST http://127.0.0.1:__PORT__/input -d '{"type":"key_down","key":"Right"}'
3. Advance host frames (replies after Draw):
   curl -s -H "$H" -X POST "http://127.0.0.1:__PORT__/step?frames=30&dt=0.0166667"
4. Capture the current frame as PNG:
   curl -s -H "$H" http://127.0.0.1:__PORT__/screenshot -o frame.png
   Or save under the screenshot root:
   curl -s -H "$H" "http://127.0.0.1:__PORT__/screenshot?path=frame.png"
5. Release held synthetic inputs:
   curl -s -H "$H" -H "Content-Type: application/json" -X POST http://127.0.0.1:__PORT__/input -d '{"type":"release_all"}'

## Optional multi-client controls
- Stream step, screenshot, and crash events via SSE:
  curl -N -H "$H" http://127.0.0.1:__PORT__/events
- Claim an exclusive driver lease (other writers get 409 Conflict; readers stay open):
  curl -s -H "$H" -X POST http://127.0.0.1:__PORT__/driver
  Send header: X-Driver-Token: <driverToken> on writes while the lease is held.
- Release the lease:
  curl -s -H "$H" -H "X-Driver-Token: <driverToken>" -X DELETE http://127.0.0.1:__PORT__/driver

## Endpoints
- GET    /llms.txt
- GET    /stats
- GET    /events                              (SSE: step, screenshot, crash)
- GET    /screenshot[?path=<rel.png>&async=1] (path is confined to the screenshot root)
- POST   /input                               (202; JSON; 409 input_disabled or driver_locked; 429 queue_full)
- POST   /pause | /resume | /quit             (202)
- POST   /step[?frames=<1..600>&dt=<sec>&async=1]
- POST   /driver | DELETE /driver

## Input types
- key_down, key_up, key_tap: {"type":"key_down","key":"<KeyCode>"}
- mouse_move: {"type":"mouse_move","x":400,"y":300}
- mouse_down, mouse_up: {"type":"mouse_down","button":"<MouseButtonCode>"}
- mouse_click: {"type":"mouse_click","button":"<MouseButtonCode>","x":400,"y":300}
- mouse_scroll: {"type":"mouse_scroll","x":0,"y":1}
- gamepad_down, gamepad_up: {"type":"gamepad_down","slot":0,"button":"<GamepadButtonCode>"}
- gamepad_axis: {"type":"gamepad_axis","slot":0,"leftX":0,"leftY":0,"rightX":0,"rightY":0,"leftTrigger":0,"rightTrigger":0}
- release_all: {"type":"release_all"}
Note: a gamepad slot (0..3) is a hardware slot; mapping slots to players is game-dependent.

## Valid names
KeyCode: A..Z, D0..D9 (or 0..9), F1..F12, Up, Down, Left, Right, Space, Enter, Escape,
  Tab, Backspace, Delete, Insert, Home, End, PageUp, PageDown, LeftShift, RightShift,
  LeftControl, RightControl, LeftAlt, RightAlt, LeftSuper, RightSuper, Grave, Minus,
  Equal, LeftBracket, RightBracket, Backslash, Semicolon, Apostrophe, Comma, Period, Slash,
  CapsLock, PrintScreen, ScrollLock, Pause, Menu, NumLock, Kp0..Kp9, KpDecimal, KpDivide,
  KpMultiply, KpSubtract, KpAdd, KpEnter, KpEqual.
MouseButtonCode: Left, Right, Middle, Extra1, Extra2, Extra3, Extra4
GamepadButtonCode: FaceUp, FaceRight, FaceDown, FaceLeft, LeftShoulder, RightShoulder,
  LeftTrigger, RightTrigger, LeftStick, RightStick, Select, Start, Home,
  DPadUp, DPadRight, DPadDown, DPadLeft
All key and button names are case-insensitive. Esc is an alias for Escape.
Xbox face aliases: A=FaceDown, B=FaceRight, X=FaceLeft, Y=FaceUp.

## Rules and limits
- Every request needs Host: 127.0.0.1:__PORT__ or localhost:__PORT__, no Origin,
  and exactly one Authorization: Bearer <token> or X-Agent-Token: <token>.
- JSON routes need Content-Type: application/json. Request bodies are capped at 65536 bytes.
- Step frames: 1..600, default 1. Step dt: finite, 0 < dt <= 1.0 seconds, default 1/60.
- Coordinates must be finite and within -1000000..1000000. Gamepad sticks range -1..1;
  triggers range 0..1. Mouse scroll uses x and y deltas.
- A step is N host-frame advances with a constant dt. One host frame can run zero, one,
  or many fixed simulation updates; it is not a promise of N fixed simulation updates.
  The fixed-step accumulator can survive between calls.
- frame counts completed host simulation frames. Paused draws do not advance frame or
  totalTimeMs. stepsExecuted counts host frames that actually advanced.
- async=1 uses SSE and is best effort. The synchronous routes are the reliable path.
  SSE has no replay; a slow subscriber can lose events. Heartbeat is a comment line.
- With a driver lease active, writes need X-Driver-Token. Reads and screenshots do not.
- ?path= accepts a simple relative ASCII path ending in .png. It rejects absolute paths,
  drive and UNC paths, backslashes, colons, dot and dot-dot segments, trailing dots or
  spaces, reserved device names, and reparse points.
- POST /input validates the entire batch before queueing. An empty batch is invalid.
"""

    template
      .Replace("__PORT__", string boundPort)
      .Replace("__WIDTH__", string width)
      .Replace("__HEIGHT__", string height)
      .Replace("__BACKEND__", if isNull backend then "" else backend)
      .Replace("__RUNTIME__", if isNull runtime then "" else runtime)
      .Replace("__SCREENSHOT_ROOT__", screenshotRoot)
      .Replace("__MAX_INPUT__", string(max 1 options.MaxPendingInputs))
      .Replace("__LEASE__", string ttlSeconds)

  let handleConnection(client: TcpClient) : Task = task {
    let mutable counted = false
    let mutable responseStarted = false
    let mutable logged = false
    let mutable logMethod = ""
    let mutable logPath = ""
    let mutable stream: NetworkStream = null

    let readCts =
      CancellationTokenSource.CreateLinkedTokenSource(shutdownCts.Token)

    let logResponse(status: int) =
      if options.Verbose && not logged then
        logged <- true

        let methodText =
          if String.IsNullOrEmpty logMethod then "-" else logMethod

        let pathText = if String.IsNullOrEmpty logPath then "-" else logPath

        log
          AgentLogLevel.Debug
          $"[Mibo.Agent] {methodText} {pathText} -> {status}"

    let writeBytes
      (status: int)
      (contentType: string)
      (extra: (string * string) list)
      (body: byte[])
      : Task = task {
      if not(isNull stream) then
        let bytes = AgentHttp.buildResponse status contentType extra body

        responseStarted <- true
        logResponse status

        use writeCts =
          CancellationTokenSource.CreateLinkedTokenSource(shutdownCts.Token)

        writeCts.CancelAfter(10_000)

        try
          try
            do! stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
            do! stream.FlushAsync(writeCts.Token)
          finally
            ()
        with
        | :? OperationCanceledException -> ()
        | :? IOException -> ()
        | :? SocketException -> ()
        | :? ObjectDisposedException -> ()
    }

    let sendJson (status: int) (write: Utf8JsonWriter -> unit) =
      writeBytes
        status
        "application/json; charset=utf-8"
        []
        (AgentJson.bytes write)

    let sendError (status: int) (code: string) (message: string) =
      sendJson status (fun writer ->
        AgentJson.writeErrorFields writer code message)

    let sendErrorWith
      (status: int)
      (code: string)
      (message: string)
      (extra: (string * string) list)
      =
      writeBytes
        status
        "application/json; charset=utf-8"
        extra
        (AgentJson.errorBytes code message)

    let sendText (status: int) (text: string) =
      writeBytes
        status
        "text/plain; charset=utf-8"
        []
        (Encoding.UTF8.GetBytes text)

    let sendContinue() : Task = task {
      if not(isNull stream) then
        let bytes = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n")

        use writeCts =
          CancellationTokenSource.CreateLinkedTokenSource(shutdownCts.Token)

        writeCts.CancelAfter(10_000)

        try
          try
            do! stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
            do! stream.FlushAsync(writeCts.Token)
          finally
            ()
        with
        | :? OperationCanceledException -> ()
        | :? IOException -> ()
        | :? SocketException -> ()
        | :? ObjectDisposedException -> ()
    }

    let mutable cleaned = 0

    let cleanup() =
      if Interlocked.Exchange(&cleaned, 1) = 0 then
        if counted then
          Interlocked.Decrement(&activeConnections) |> ignore

        try
          readCts.Dispose()
        with _ ->
          ()

        try
          client.Close()
        with _ ->
          ()

    try
      stream <- client.GetStream()
      client.NoDelay <- true
      let active = Interlocked.Increment(&activeConnections)
      counted <- true

      if active > 64 then
        do! sendError 503 "server_busy" "Too many active connections."
      elif Volatile.Read(&shuttingDown) <> 0 then
        do! sendError 503 "shutting_down" "The agent server is shutting down."
      else
        readCts.CancelAfter(10_000)

        let! headResult =
          AgentHttp.readHeaderBlock stream readCts.Token (fun () ->
            Volatile.Read(&shuttingDown) <> 0)

        readCts.CancelAfter(Timeout.Infinite)

        match headResult with
        | Error AgentHttp.HeaderReadError.NoRequest -> ()
        | Error AgentHttp.HeaderReadError.TooLarge ->
          do!
            sendError
              413
              "headers_too_large"
              "Request headers exceed 8192 bytes."
        | Error AgentHttp.HeaderReadError.TimedOut ->
          do!
            sendError
              408
              "request_timeout"
              "Timed out while reading request headers."
        | Error AgentHttp.HeaderReadError.Incomplete ->
          do!
            sendError
              400
              "bad_request"
              "The request ended before the headers were complete."
        | Error AgentHttp.HeaderReadError.Malformed ->
          do! sendError 400 "bad_request" "Bare line feed is not allowed."
        | Error AgentHttp.HeaderReadError.Canceled -> ()
        | Ok block ->
          match AgentHttp.parseHead block.Bytes with
          | Error err -> do! sendError err.Status err.Code err.Message
          | Ok req ->
            logMethod <- req.Method
            logPath <- req.Path

            let hostOk =
              match req.Headers.TryGetValue "Host" with
              | true, host ->
                host.Equals(
                  $"127.0.0.1:{boundPort}",
                  StringComparison.OrdinalIgnoreCase
                )
                || host.Equals(
                  $"localhost:{boundPort}",
                  StringComparison.OrdinalIgnoreCase
                )
              | _ -> false

            let sessionOk =
              let auth =
                match req.Headers.TryGetValue "Authorization" with
                | true, value -> Some value
                | _ -> None

              let agentHeader =
                match req.Headers.TryGetValue "X-Agent-Token" with
                | true, value -> Some value
                | _ -> None

              let supplied =
                match auth, agentHeader with
                | Some value, None ->
                  if
                    value.StartsWith(
                      "Bearer ",
                      StringComparison.OrdinalIgnoreCase
                    )
                  then
                    Some(value.Substring("Bearer ".Length))
                  else
                    None
                | None, Some value when value.Length > 0 -> Some value
                | _ -> None

              match supplied with
              | Some value ->
                let actualBytes = Encoding.UTF8.GetBytes value

                actualBytes.Length = tokenBytes.Length
                && CryptographicOperations.FixedTimeEquals(
                  tokenBytes.AsSpan(),
                  actualBytes.AsSpan()
                )
              | None -> false

            if not hostOk then
              do! sendError 403 "forbidden" "Invalid or missing Host header."
            elif req.Headers.ContainsKey "Origin" then
              do! sendError 403 "forbidden" "Origin header is not allowed."
            elif not sessionOk then
              do!
                sendError 401 "unauthorized" "Missing or invalid session token."
            elif Volatile.Read(&shuttingDown) <> 0 then
              do!
                sendError
                  503
                  "shutting_down"
                  "The agent server is shutting down."
            elif block.Extra.Length > 0 && req.ContentLength = 0 then
              do!
                sendError
                  400
                  "bad_request"
                  "Pipelined requests are not supported."
            elif req.Method = "GET" && req.ContentLength > 0 then
              do!
                sendError
                  400
                  "bad_request"
                  "GET requests must not have a request body."
            elif
              req.Method = "CONNECT"
              || (req.Method <> "GET"
                  && req.Method <> "POST"
                  && req.Method <> "DELETE")
            then
              do!
                sendErrorWith 405 "method_not_allowed" "Method not allowed." [
                  "Allow", "GET, POST, DELETE"
                ]
            else
              let allowedMethods =
                match req.Path with
                | "/llms.txt"
                | "/stats"
                | "/screenshot"
                | "/events" -> Some [| "GET" |]
                | "/input"
                | "/pause"
                | "/resume"
                | "/step"
                | "/quit" -> Some [| "POST" |]
                | "/driver" -> Some [| "POST"; "DELETE" |]
                | _ -> None

              match allowedMethods with
              | None -> do! sendError 404 "not_found" "Route not found."
              | Some methods ->
                if not(Array.contains req.Method methods) then
                  do!
                    sendErrorWith
                      405
                      "method_not_allowed"
                      "Method not allowed for this route."
                      [ "Allow", String.concat ", " methods ]
                else
                  match AgentQuery.parse req.Query with
                  | Error message -> do! sendError 400 "invalid_query" message
                  | Ok query ->
                    let driverToken =
                      match req.Headers.TryGetValue "X-Driver-Token" with
                      | true, value when value.Length > 0 -> Some value
                      | _ -> None

                    let isJsonContentType =
                      match req.Headers.TryGetValue "Content-Type" with
                      | true, value ->
                        let separator = value.IndexOf ';'

                        let mediaType =
                          (if separator >= 0 then
                             value.Substring(0, separator)
                           else
                             value)
                            .Trim()

                        mediaType.Equals(
                          "application/json",
                          StringComparison.OrdinalIgnoreCase
                        )
                      | _ -> false

                    let tryQuery name =
                      match query.TryGetValue name with
                      | true, value -> Some value
                      | _ -> None

                    let sendDriverLocked() =
                      sendError
                        409
                        "driver_locked"
                        "A driver lease is held. Send the X-Driver-Token header."

                    let readBodyForRequest() = task {
                      if req.ExpectContinue then
                        do! sendContinue()

                      readCts.CancelAfter(10_000)

                      let! bodyResult =
                        AgentHttp.readBody
                          stream
                          client
                          block.Extra
                          req.ContentLength
                          readCts.Token
                          (fun () -> Volatile.Read(&shuttingDown) <> 0)

                      readCts.CancelAfter(Timeout.Infinite)
                      return bodyResult
                    }

                    let parseBoolQuery name =
                      match tryQuery name with
                      | None -> Ok false
                      | Some value when
                        value = "1"
                        || value.Equals(
                          "true",
                          StringComparison.OrdinalIgnoreCase
                        )
                        ->
                        Ok true
                      | Some value when
                        value = "0"
                        || value.Equals(
                          "false",
                          StringComparison.OrdinalIgnoreCase
                        )
                        ->
                        Ok false
                      | Some _ ->
                        Error
                          $"The {name} parameter must be 1, 0, true, or false."

                    match req.Method, req.Path with
                    | "GET", "/llms.txt" -> do! sendText 200 (buildLlmsText())
                    | "GET", "/stats" ->
                      let frame = Volatile.Read(&statFrame)

                      let totalTimeMs =
                        float(Volatile.Read(&statTotalTicks))
                        / float TimeSpan.TicksPerMillisecond

                      let paused = Volatile.Read(&statPaused) <> 0
                      let width = Volatile.Read(&statWidth)
                      let height = Volatile.Read(&statHeight)
                      let inFlight = Volatile.Read(&stepInFlight) <> 0
                      let profilerBox = Volatile.Read(&latestProfilerBox)

                      let profiler =
                        if isNull profilerBox then
                          ValueNone
                        else
                          ValueSome(profilerBox :?> FrameStats)

                      do!
                        sendJson 200 (fun writer ->
                          AgentJson.writeStats
                            writer
                            frame
                            totalTimeMs
                            paused
                            width
                            height
                            inFlight
                            profiler)
                    | "GET", "/screenshot" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      else
                        let pathParameter = tryQuery "path"

                        let asyncResult = parseBoolQuery "async"

                        match asyncResult with
                        | Error message ->
                          do! sendError 400 "invalid_query" message
                        | Ok isAsync ->
                          let validatedPath =
                            match pathParameter with
                            | None -> Ok ValueNone
                            | Some raw ->
                              AgentPaths.validate screenshotRoot raw
                              |> Result.map ValueSome
                              |> Result.mapError(fun message ->
                                let error: AgentHttp.HttpError = {
                                  Status = 400
                                  Code = "invalid_path"
                                  Message = message
                                }

                                error)

                          match validatedPath with
                          | Error err ->
                            do! sendError err.Status err.Code err.Message
                          | Ok path ->
                            if isAsync && path.IsNone then
                              do!
                                sendError
                                  400
                                  "invalid_query"
                                  "The async parameter requires the path parameter."
                            else
                              let mutable reserved = false
                              let mutable retry = true

                              while retry do
                                let current = Volatile.Read(&activeShotWaiters)

                                if current >= 64 then
                                  retry <- false
                                elif
                                  Interlocked.CompareExchange(
                                    &activeShotWaiters,
                                    current + 1,
                                    current
                                  )
                                    =
                                    current
                                then
                                  reserved <- true
                                  retry <- false

                              if not reserved then
                                do!
                                  sendError
                                    429
                                    "queue_full"
                                    "Too many pending screenshot requests."
                              else
                                let id = nextId()

                                let waiter =
                                  new ScreenshotWaiter(id, path, isAsync)

                                shotWaiters.Enqueue waiter

                                if isAsync then
                                  do!
                                    sendJson 202 (fun writer ->
                                      writer.WriteStartObject()
                                      writer.WriteBoolean("ok", true)
                                      writer.WriteNumber("id", id)
                                      writer.WriteEndObject())
                                else
                                  let! replyOption = task {
                                    try
                                      let! reply =
                                        waiter.Completion.Task.WaitAsync(
                                          TimeSpan.FromSeconds 60.0,
                                          shutdownCts.Token
                                        )

                                      return ValueSome reply
                                    with
                                    | :? TimeoutException -> return ValueNone
                                    | :? OperationCanceledException ->
                                      return ValueNone
                                  }

                                  match replyOption with
                                  | ValueNone ->
                                    if waiter.TryComplete() then
                                      Interlocked.Decrement(&activeShotWaiters)
                                      |> ignore

                                    if
                                      not shutdownCts.IsCancellationRequested
                                    then
                                      do!
                                        sendError
                                          503
                                          "request_timeout"
                                          "The screenshot request timed out."
                                  | ValueSome(ScreenshotError message) ->
                                    match message with
                                    | "shutting_down"
                                    | "game_exited" ->
                                      do!
                                        sendError
                                          503
                                          "shutting_down"
                                          "The game stopped before the screenshot completed."
                                    | _ ->
                                      do!
                                        sendError
                                          500
                                          "screenshot_failed"
                                          message
                                  | ValueSome(ScreenshotOk(png,
                                                           width,
                                                           height,
                                                           frame,
                                                           path)) ->
                                    match path with
                                    | ValueSome fullPath ->
                                      do!
                                        sendJson 200 (fun writer ->
                                          AgentJson.writeScreenshotResult
                                            writer
                                            id
                                            fullPath
                                            frame
                                            width
                                            height)
                                    | ValueNone ->
                                      do!
                                        writeBytes
                                          200
                                          "image/png"
                                          [
                                            "X-Mibo-Frame", string frame
                                            "X-Mibo-Width", string width
                                            "X-Mibo-Height", string height
                                          ]
                                          png
                    | "GET", "/events" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      else
                        match tryRegisterSse() with
                        | None ->
                          if
                            Volatile.Read(&sseClosed) <> 0
                            || Volatile.Read(&shuttingDown) <> 0
                          then
                            do!
                              sendError
                                503
                                "shutting_down"
                                "Event streaming is closing."
                          else
                            do!
                              sendError
                                429
                                "subscriber_limit"
                                "Too many event stream subscribers."
                        | Some subscriber ->
                          try
                            responseStarted <- true
                            logResponse 200

                            let headers =
                              "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n"

                            let headerBytes = Encoding.ASCII.GetBytes headers

                            use headerCts =
                              CancellationTokenSource.CreateLinkedTokenSource(
                                shutdownCts.Token
                              )

                            headerCts.CancelAfter(10_000)
                            let mutable headersSent = true

                            try
                              do!
                                stream.WriteAsync(
                                  headerBytes,
                                  0,
                                  headerBytes.Length,
                                  headerCts.Token
                                )

                              do! stream.FlushAsync(headerCts.Token)
                            with
                            | :? OperationCanceledException ->
                              headersSent <- false
                            | :? IOException -> headersSent <- false
                            | :? SocketException -> headersSent <- false
                            | :? ObjectDisposedException -> headersSent <- false

                            if headersSent then
                              do! streamSse stream subscriber shutdownCts.Token
                          finally
                            unregisterSse subscriber
                    | "POST", "/input" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      elif not(checkWriteAccess driverToken) then
                        do! sendDriverLocked()
                      elif overlay.IsNone then
                        do!
                          sendError
                            409
                            "input_disabled"
                            "Input is disabled. The game was not started with input."
                      elif not isJsonContentType then
                        do!
                          sendError
                            415
                            "unsupported_media_type"
                            "Content-Type must be application/json."
                      elif req.ContentLength = 0 then
                        do!
                          sendError
                            400
                            "invalid_input"
                            "The request body is required."
                      else
                        let! bodyResult = readBodyForRequest()

                        match bodyResult with
                        | Error err ->
                          do! sendError err.Status err.Code err.Message
                        | Ok body ->
                          match AgentInput.parse body with
                          | Error message ->
                            do! sendError 400 "invalid_input" message
                          | Ok operations ->
                            match overlay with
                            | ValueSome inputOverlay ->
                              if inputOverlay.TryEnqueue operations then
                                refreshWriteLease driverToken
                                do! sendJson 202 AgentJson.writeOkFields
                              else
                                do!
                                  sendError
                                    429
                                    "queue_full"
                                    "The input queue is full."
                            | ValueNone ->
                              do!
                                sendError
                                  409
                                  "input_disabled"
                                  "Input is disabled. The game was not started with input."
                    | "POST", "/pause"
                    | "POST", "/resume" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      elif not(checkWriteAccess driverToken) then
                        do! sendDriverLocked()
                      elif req.ContentLength > 0 then
                        do!
                          sendError
                            400
                            "bad_request"
                            "This route does not accept a request body."
                      else
                        let message =
                          if req.Path = "/pause" then
                            AgentControlMsg.Pause
                          else
                            AgentControlMsg.Resume

                        if enqueueControl message then
                          refreshWriteLease driverToken
                          do! sendJson 202 AgentJson.writeOkFields
                        else
                          do!
                            sendError
                              429
                              "queue_full"
                              "The control queue is full."
                    | "POST", "/step" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      elif not(checkWriteAccess driverToken) then
                        do! sendDriverLocked()
                      elif req.ContentLength > 0 then
                        do!
                          sendError
                            400
                            "bad_request"
                            "The step route accepts query parameters only."
                      else
                        let framesResult =
                          match tryQuery "frames" with
                          | None -> Ok 1
                          | Some value ->
                            match
                              Int32.TryParse(
                                value,
                                NumberStyles.None,
                                CultureInfo.InvariantCulture
                              )
                            with
                            | true, frames when frames >= 1 && frames <= 600 ->
                              Ok frames
                            | _ ->
                              Error(
                                "The frames parameter must be an integer from 1 to 600."
                              )

                        let dtResult =
                          match tryQuery "dt" with
                          | None -> Ok(1.0 / 60.0)
                          | Some value ->
                            let floatStyle =
                              NumberStyles.AllowLeadingSign
                              ||| NumberStyles.AllowDecimalPoint
                              ||| NumberStyles.AllowExponent

                            match
                              Double.TryParse(
                                value,
                                floatStyle,
                                CultureInfo.InvariantCulture
                              )
                            with
                            | true, dt when
                              Double.IsFinite dt && dt > 0.0 && dt <= 1.0
                              ->
                              Ok dt
                            | _ ->
                              Error(
                                "The dt parameter must be a finite number greater than 0 and at most 1.0."
                              )

                        let asyncResult = parseBoolQuery "async"

                        match framesResult, dtResult, asyncResult with
                        | Error message, _, _
                        | _, Error message, _
                        | _, _, Error message ->
                          do! sendError 400 "invalid_query" message
                        | Ok frames, Ok dt, Ok isAsync ->
                          if
                            Interlocked.CompareExchange(&stepInFlight, 1, 0)
                            <> 0
                          then
                            do!
                              sendError
                                409
                                "step_in_progress"
                                "A step request is already in progress."
                          else
                            let id = nextId()

                            let request =
                              new StepRequest(
                                id,
                                frames,
                                TimeSpan.FromSeconds dt,
                                isAsync
                              )

                            Interlocked.Exchange(&activeStep, request) |> ignore

                            if enqueueControl(AgentControlMsg.Step request) then
                              refreshWriteLease driverToken

                              if isAsync then
                                do!
                                  sendJson 202 (fun writer ->
                                    writer.WriteStartObject()
                                    writer.WriteBoolean("ok", true)
                                    writer.WriteNumber("id", id)
                                    writer.WriteEndObject())
                              else
                                let! replyOption = task {
                                  try
                                    let! reply =
                                      request.Completion.Task.WaitAsync(
                                        TimeSpan.FromSeconds 120.0,
                                        shutdownCts.Token
                                      )

                                    return ValueSome reply
                                  with
                                  | :? TimeoutException -> return ValueNone
                                  | :? OperationCanceledException ->
                                    return ValueNone
                                }

                                match replyOption with
                                | ValueNone ->
                                  if request.TryComplete() then
                                    Interlocked.Exchange(&stepInFlight, 0)
                                    |> ignore

                                    Interlocked.CompareExchange(
                                      &activeStep,
                                      Unchecked.defaultof<StepRequest>,
                                      request
                                    )
                                    |> ignore

                                  if
                                    not shutdownCts.IsCancellationRequested
                                  then
                                    do!
                                      sendError
                                        503
                                        "request_timeout"
                                        "The step request timed out."
                                | ValueSome(StepError message) ->
                                  match message with
                                  | "shutting_down"
                                  | "game_exited" ->
                                    do!
                                      sendError
                                        503
                                        "shutting_down"
                                        "The game stopped before the step completed."
                                  | "step_in_progress" ->
                                    do!
                                      sendError
                                        409
                                        "step_in_progress"
                                        "A step request is already in progress."
                                  | _ -> do! sendError 500 "step_failed" message
                                | ValueSome(StepOk result) ->
                                  do!
                                    sendJson 200 (fun writer ->
                                      AgentJson.writeStepResult
                                        writer
                                        id
                                        result)
                            else
                              if request.TryComplete() then
                                Interlocked.Exchange(&stepInFlight, 0) |> ignore

                                Interlocked.CompareExchange(
                                  &activeStep,
                                  Unchecked.defaultof<StepRequest>,
                                  request
                                )
                                |> ignore

                              do!
                                sendError
                                  429
                                  "queue_full"
                                  "The control queue is full."
                    | "POST", "/quit" ->
                      if not(checkWriteAccess driverToken) then
                        do! sendDriverLocked()
                      elif req.ContentLength > 0 then
                        do!
                          sendError
                            400
                            "bad_request"
                            "This route does not accept a request body."
                      else
                        Volatile.Write(&quitRequested, 1)
                        refreshWriteLease driverToken
                        do! sendJson 202 AgentJson.writeOkFields
                    | "POST", "/driver" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      elif req.ContentLength > 0 then
                        do!
                          sendError
                            400
                            "bad_request"
                            "This route does not accept a request body."
                      else
                        match claimDriver driverToken with
                        | Some claimed ->
                          do!
                            sendJson 200 (fun writer ->
                              AgentJson.writeDriver writer claimed ttlSeconds)
                        | None -> do! sendDriverLocked()
                    | "DELETE", "/driver" ->
                      if Volatile.Read(&quitRequested) <> 0 then
                        do!
                          sendError 503 "shutting_down" "The game is quitting."
                      elif req.ContentLength > 0 then
                        do!
                          sendError
                            400
                            "bad_request"
                            "This route does not accept a request body."
                      else if releaseDriver driverToken then
                        do! sendJson 200 AgentJson.writeOkFields
                      else
                        do! sendDriverLocked()
                    | _ -> do! sendError 404 "not_found" "Route not found."

      cleanup()
    with
    | :? OperationCanceledException -> cleanup()
    | :? IOException -> cleanup()
    | :? SocketException -> cleanup()
    | :? ObjectDisposedException -> cleanup()
    | ex ->
      log AgentLogLevel.Warning $"[Mibo.Agent] Request failed: {ex.Message}"

      if not responseStarted && not(isNull stream) then
        try
          do!
            writeBytes
              500
              "application/json; charset=utf-8"
              []
              (AgentJson.errorBytes "internal_error" "Internal server error.")
        with _ ->
          ()

      cleanup()
  }

  let acceptLoop() : Task = task {
    let mutable running = true

    while running do
      try
        let! client = listener.AcceptTcpClientAsync(shutdownCts.Token).AsTask()

        let id = Interlocked.Increment(&nextConnectionId)

        let handler = Task.Run(Func<Task>(fun () -> handleConnection client))

        connections[id] <- handler

        handler.ContinueWith(fun (_: Task) ->
          connections.TryRemove id |> ignore)
        |> ignore
      with
      | :? OperationCanceledException -> running <- false
      | :? ObjectDisposedException -> running <- false
      | :? SocketException -> running <- false
      | ex ->
        if Volatile.Read(&shuttingDown) = 0 then
          log AgentLogLevel.Warning $"[Mibo.Agent] Accept failed: {ex.Message}"
        else
          running <- false

    return ()
  }

  let disposeCore() =
    if Interlocked.Exchange(&disposed, 1) = 0 then
      Volatile.Write(&shuttingDown, 1)
      Volatile.Write(&sseClosed, 1)

      (try
        listener.Stop()
       with _ ->
         ())

      (try
        shutdownCts.Cancel()
       with _ ->
         ())

      for entry in subscribers do
        entry.Value.Channel.Writer.TryComplete() |> ignore

      let pendingShots = ResizeArray<ScreenshotWaiter>()

      let mutable waiter = Unchecked.defaultof<ScreenshotWaiter>

      while shotWaiters.TryDequeue(&waiter) do
        if not(isNull waiter) then
          pendingShots.Add waiter

      failScreenshotsCore pendingShots "shutting_down"
      let active = Volatile.Read(&activeStep)

      if not(isNull active) then
        failStepCore active "shutting_down"

      let mutable message = Unchecked.defaultof<AgentControlMsg>

      while controlQueue.TryDequeue(&message) do
        match message with
        | AgentControlMsg.Step request -> failStepCore request "shutting_down"
        | _ -> ()

      Interlocked.Exchange(&pendingControl, 0) |> ignore

      try
        let tasks = connections.Values |> Seq.toArray

        if tasks.Length > 0 then
          Task.WaitAll(tasks, 500) |> ignore
      with _ ->
        ()

      for entry in subscribers do
        entry.Value.Done.TrySetResult() |> ignore

      (try
        shutdownCts.Dispose()
       with _ ->
         ())

      log AgentLogLevel.Info "[Mibo.Agent] Stopped"

  /// <summary>The bound loopback port.</summary>
  member _.Port = boundPort
  /// <summary>The per-run session token.</summary>
  member _.Token = token
  /// <summary>The base URL for the bound loopback port.</summary>
  member _.BaseUrl = baseUrl
  /// <summary>The canonical screenshot root for ?path= writes.</summary>
  member _.ScreenshotRoot = screenshotRoot
  /// <summary>Whether POST /quit set the shutdown flag.</summary>
  member _.QuitRequested = Volatile.Read(&quitRequested) <> 0

  /// <summary>Logs the bootstrap line and starts the accept loop.</summary>
  member _.StartListening() =
    if
      Interlocked.Exchange(&started, 1) = 0 && Volatile.Read(&disposed) = 0
    then
      log
        AgentLogLevel.Info
        $"[Mibo.Agent] Listening on {baseUrl} token={token} (docs: /llms.txt)"

      acceptLoop() |> ignore

  /// <summary>Publishes frame statistics for HTTP readers.</summary>
  member _.UpdateStats
    (
      frame: int64,
      totalTime: TimeSpan,
      paused: bool,
      width: int,
      height: int,
      profiler: FrameStats voption
    ) =
    Volatile.Write(&statFrame, frame)
    Volatile.Write(&statTotalTicks, totalTime.Ticks)
    Volatile.Write(&statPaused, if paused then 1 else 0)
    Volatile.Write(&statWidth, width)
    Volatile.Write(&statHeight, height)

    let changed =
      match latestProfilerValue, profiler with
      | ValueNone, ValueNone -> false
      | ValueSome previous, ValueSome current ->
        not(FrameStatsCompare.equal previous current)
      | _ -> true

    if changed then
      latestProfilerValue <- profiler

      match profiler with
      | ValueSome stats -> Volatile.Write(&latestProfilerBox, box stats)
      | ValueNone -> Volatile.Write(&latestProfilerBox, (null: obj))

  /// <summary>Drains one control message without blocking.</summary>
  member _.TryDequeueControl() : AgentControlMsg voption =
    let mutable message = Unchecked.defaultof<AgentControlMsg>

    if controlQueue.TryDequeue(&message) then
      Interlocked.Decrement(&pendingControl) |> ignore
      ValueSome message
    else
      ValueNone

  /// <summary>Moves pending screenshot waiters into a batch without blocking.</summary>
  member _.DrainScreenshotWaiters(batch: ResizeArray<ScreenshotWaiter>) =
    let mutable count = 0

    if not(isNull batch) then
      let mutable waiter = Unchecked.defaultof<ScreenshotWaiter>

      while shotWaiters.TryDequeue(&waiter) do
        if not(isNull waiter) && not waiter.IsCompleted then
          batch.Add waiter
          count <- count + 1

    count

  /// <summary>Completes all waiters in a batch with one captured PNG.</summary>
  member _.CompleteScreenshots
    (
      batch: ResizeArray<ScreenshotWaiter>,
      png: byte[],
      width: int,
      height: int,
      frame: int64
    ) =
    completeScreenshotsCore batch png width height frame

  /// <summary>Fails all pending waiters in a batch.</summary>
  member _.FailScreenshots
    (batch: ResizeArray<ScreenshotWaiter>, message: string)
    =
    failScreenshotsCore batch message

  /// <summary>Completes the active step after the final draw.</summary>
  member _.CompleteStep
    (
      request: StepRequest,
      frame: int64,
      stepsExecuted: int,
      shouldQuit: bool,
      totalTime: TimeSpan,
      paused: bool
    ) =
    completeStepCore request frame stepsExecuted shouldQuit totalTime paused

  /// <summary>Fails the active step and releases the step slot.</summary>
  member _.FailStep(request: StepRequest, message: string) =
    failStepCore request message

  /// <summary>Publishes a generic crash event, closes SSE subscribers, and waits at most 250 ms.</summary>
  member _.PublishCrashAndFlush(message: string) =
    publishCrashAndFlushCore message

  /// <summary>Stops the server, fails pending waiters, and logs Stopped.</summary>
  member this.Dispose() = disposeCore()

  interface IDisposable with
    member this.Dispose() = this.Dispose()
