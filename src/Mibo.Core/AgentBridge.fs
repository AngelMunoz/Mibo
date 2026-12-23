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

module AgentResult =
  type Builder() =
    member inline _.Bind
      (result: Result<'a, 'error>, continuation: 'a -> Result<'b, 'error>)
      : Result<'b, 'error> =
      Result.bind continuation result

    member inline _.Return(value: 'a) : Result<'a, 'error> = Ok value

    member inline _.ReturnFrom
      (result: Result<'a, 'error>)
      : Result<'a, 'error> =
      result

  let agentResult = Builder()

[<Struct>]
[<RequireQualifiedAccess>]
type AgentLogLevel =
  | Info
  | Warning
  | Error
  | Debug

module AgentLog =
  let console(level: AgentLogLevel, message: string) =
    match level with
    | AgentLogLevel.Warning
    | AgentLogLevel.Error -> Console.Error.WriteLine message
    | AgentLogLevel.Info
    | AgentLogLevel.Debug -> Console.Out.WriteLine message

type AgentOptions = {
  Port: int voption
  StartPaused: bool
  ScreenshotRoot: string voption
  MaxPendingInputs: int
  DriverLeaseSeconds: int
  Verbose: bool
  Log: (AgentLogLevel -> string -> unit) voption
}

[<RequireQualifiedAccess>]
type AgentOptionsError =
  | PortOutOfRange of port: int
  | MaxPendingInputsOutOfRange of value: int
  | DriverLeaseSecondsOutOfRange of value: int
  | ScreenshotRootBlank
  | ScreenshotRootInvalid of detail: string

module AgentOptions =
  let defaults: AgentOptions = {
    Port = ValueNone
    StartPaused = false
    ScreenshotRoot = ValueNone
    MaxPendingInputs = 256
    DriverLeaseSeconds = 30
    Verbose = false
    Log = ValueNone
  }

  let errorMessage(error: AgentOptionsError) =
    match error with
    | AgentOptionsError.PortOutOfRange port ->
      $"The pinned agent port {port} is outside 0..65535."
    | AgentOptionsError.MaxPendingInputsOutOfRange value ->
      $"MaxPendingInputs must be at least 1. Got {value}."
    | AgentOptionsError.DriverLeaseSecondsOutOfRange value ->
      $"DriverLeaseSeconds must be at least 1. Got {value}."
    | AgentOptionsError.ScreenshotRootBlank ->
      "The screenshot root must not be blank."
    | AgentOptionsError.ScreenshotRootInvalid detail ->
      $"The screenshot root is not a valid path: {detail}"

  let validate(options: AgentOptions) : Result<unit, AgentOptionsError list> =
    let mutable errors: AgentOptionsError list = []

    let add error = errors <- error :: errors

    match options.Port with
    | ValueSome port ->
      if port < 0 || port > 65535 then
        add(AgentOptionsError.PortOutOfRange port)
    | ValueNone -> ()

    if options.MaxPendingInputs < 1 then
      add(AgentOptionsError.MaxPendingInputsOutOfRange options.MaxPendingInputs)

    if options.DriverLeaseSeconds < 1 then
      add(
        AgentOptionsError.DriverLeaseSecondsOutOfRange
          options.DriverLeaseSeconds
      )

    match options.ScreenshotRoot with
    | ValueNone -> ()
    | ValueSome root ->
      if String.IsNullOrWhiteSpace root then
        add AgentOptionsError.ScreenshotRootBlank
      else
        try
          Path.GetFullPath root |> ignore
        with
        | :? ArgumentException as ex ->
          add(AgentOptionsError.ScreenshotRootInvalid ex.Message)
        | :? NotSupportedException as ex ->
          add(AgentOptionsError.ScreenshotRootInvalid ex.Message)
        | :? PathTooLongException as ex ->
          add(AgentOptionsError.ScreenshotRootInvalid ex.Message)
        | :? System.Security.SecurityException as ex ->
          add(AgentOptionsError.ScreenshotRootInvalid ex.Message)

    if errors.IsEmpty then Ok() else Error(List.rev errors)

type AgentConfig = {
  Options: AgentOptions
  RequireFlag: bool
}

type internal AgentStartup = { Options: AgentOptions; Hidden: bool }

[<RequireQualifiedAccess>]
type internal AgentPortError =
  | NotANumber of source: string * text: string
  | OutOfRange of source: string * value: int

[<RequireQualifiedAccess>]
type internal AgentStartupError =
  | MissingPortValue of flag: string
  | InvalidPort of AgentPortError
  | InvalidOptions of AgentOptionsError list

module internal AgentStartup =
  let truthy(value: string) =
    let trimmed = value.Trim()

    trimmed = "1" || trimmed.Equals("true", StringComparison.OrdinalIgnoreCase)

  let envValue(getEnv: string -> string option, name: string) =
    getEnv name |> Option.filter(String.IsNullOrWhiteSpace >> not)

  let parsePort(source: string, text: string) : Result<int, AgentPortError> =
    match
      Int32.TryParse(
        text.Trim(),
        NumberStyles.None,
        CultureInfo.InvariantCulture
      )
    with
    | true, port when port >= 0 && port <= 65535 -> Ok port
    | true, port -> Error(AgentPortError.OutOfRange(source, port))
    | _ -> Error(AgentPortError.NotANumber(source, text))

  let errorMessage(error: AgentStartupError) =
    match error with
    | AgentStartupError.MissingPortValue flag -> $"Missing value for {flag}."
    | AgentStartupError.InvalidPort portError ->
      match portError with
      | AgentPortError.NotANumber(source, text) ->
        $"Invalid {source} value '{text}'. Use an integer from 0 to 65535."
      | AgentPortError.OutOfRange(source, value) ->
        $"Invalid {source} value '{value}'. Use an integer from 0 to 65535."
    | AgentStartupError.InvalidOptions errors ->
      errors |> List.map AgentOptions.errorMessage |> String.concat " "

  let hasArg(args: string[], name: string) =
    args
    |> Array.exists(fun arg ->
      String.Equals(arg, name, StringComparison.Ordinal))

  let boolFromArgs(args: string[], name: string) =
    let prefix = name + "="

    args
    |> Array.rev
    |> Array.tryPick(fun arg ->
      if String.Equals(arg, name, StringComparison.Ordinal) then
        Some true
      elif arg.StartsWith(prefix, StringComparison.Ordinal) then
        Some(truthy(arg.Substring(prefix.Length)))
      else
        None)

  [<TailCall>]
  let rec scanPort
    (args: string[])
    (index: int)
    (last: int option)
    : Result<int option, AgentStartupError> =
    if index >= args.Length then
      Ok last
    else
      let arg = args[index]

      if String.Equals(arg, "--agent-port", StringComparison.Ordinal) then
        if index + 1 >= args.Length then
          Error(AgentStartupError.MissingPortValue "--agent-port")
        else
          match parsePort("--agent-port", args[index + 1]) with
          | Ok port -> scanPort args (index + 2) (Some port)
          | Error error -> Error(AgentStartupError.InvalidPort error)
      elif arg.StartsWith("--agent-port=", StringComparison.Ordinal) then
        match
          parsePort("--agent-port", arg.Substring("--agent-port=".Length))
        with
        | Ok port -> scanPort args (index + 1) (Some port)
        | Error error -> Error(AgentStartupError.InvalidPort error)
      else
        scanPort args (index + 1) last

  let scanPortArgs(args: string[]) : Result<int option, AgentStartupError> =
    scanPort args 0 None

  let choosePort
    (args: string[], getEnv: string -> string option, fallback: int voption)
    : Result<int voption, AgentStartupError> =
    match scanPortArgs args with
    | Error error -> Error error
    | Ok(Some port) -> Ok(ValueSome port)
    | Ok None ->
      match envValue(getEnv, "MIBO_AGENT_PORT") with
      | Some value ->
        parsePort("MIBO_AGENT_PORT", value)
        |> Result.map ValueSome
        |> Result.mapError AgentStartupError.InvalidPort
      | None -> Ok fallback

  let activationEnabled(args: string[], getEnv: string -> string option) =
    hasArg(args, "--agent")
    || (match envValue(getEnv, "MIBO_AGENT") with
        | Some value -> truthy value
        | None -> false)

  let resolveActive
    (args: string[], getEnv: string -> string option, config: AgentConfig)
    : Result<AgentStartup voption, AgentStartupError> =
    let boolOption(flag: string, envName: string, fallback: bool) =
      match boolFromArgs(args, flag) with
      | Some value -> value
      | None ->
        match envValue(getEnv, envName) with
        | Some value -> truthy value
        | None -> fallback

    AgentResult.agentResult {
      let! port = choosePort(args, getEnv, config.Options.Port)

      let paused =
        boolOption(
          "--agent-paused",
          "MIBO_AGENT_PAUSED",
          config.Options.StartPaused
        )

      let verbose =
        boolOption(
          "--agent-verbose",
          "MIBO_AGENT_VERBOSE",
          config.Options.Verbose
        )

      let hidden = boolOption("--agent-hidden", "MIBO_AGENT_HIDDEN", false)

      let options = {
        config.Options with
            Port = port
            StartPaused = paused
            Verbose = verbose
      }

      do!
        AgentOptions.validate options
        |> Result.mapError AgentStartupError.InvalidOptions

      return ValueSome { Options = options; Hidden = hidden }
    }

  let resolveWith
    (
      args: string[],
      getEnv: string -> string option,
      config: AgentConfig voption
    ) : Result<AgentStartup voption, AgentStartupError> =
    match config with
    | ValueNone -> Ok ValueNone
    | ValueSome config ->
      if not config.RequireFlag then
        AgentOptions.validate config.Options
        |> Result.map(fun () ->
          ValueSome {
            Options = config.Options
            Hidden = false
          })
        |> Result.mapError AgentStartupError.InvalidOptions
      elif not(activationEnabled(args, getEnv)) then
        Ok ValueNone
      else
        resolveActive(args, getEnv, config)

  let resolve
    (log: AgentLogLevel -> string -> unit)
    (config: AgentConfig voption)
    : AgentStartup voption =
    let args = Environment.GetCommandLineArgs()

    let getEnv(name: string) =
      Environment.GetEnvironmentVariable name |> Option.ofObj

    match resolveWith(args, getEnv, config) with
    | Ok startup -> startup
    | Error error ->
      try
        log AgentLogLevel.Error $"[Mibo.Agent] {errorMessage error}"
      with _ ->
        ()

      ValueNone

type internal AgentStepResult = {
  Frame: int64
  StepsExecuted: int
  ShouldQuit: bool
  TotalTimeMs: float
  Paused: bool
}

[<RequireQualifiedAccess>]
type internal AgentFailure =
  | ShuttingDown
  | GameExited
  | StepInProgress
  | StepFailed of message: string
  | ScreenshotFailed of message: string
  | StateFailed of message: string

module internal AgentFailure =
  let message(failure: AgentFailure) =
    match failure with
    | AgentFailure.ShuttingDown -> "shutting_down"
    | AgentFailure.GameExited -> "game_exited"
    | AgentFailure.StepInProgress -> "step_in_progress"
    | AgentFailure.StepFailed message -> message
    | AgentFailure.ScreenshotFailed message -> message
    | AgentFailure.StateFailed message -> message

  let stepEventCode(failure: AgentFailure) =
    match failure with
    | AgentFailure.ShuttingDown
    | AgentFailure.GameExited -> "shutting_down"
    | AgentFailure.StepInProgress -> "step_in_progress"
    | AgentFailure.StepFailed _
    | AgentFailure.ScreenshotFailed _
    | AgentFailure.StateFailed _ -> "step_failed"

type internal AgentStepReply =
  | StepOk of AgentStepResult
  | StepError of AgentFailure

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

type internal AgentControlMsg =
  | Pause
  | Resume
  | Step of StepRequest

type internal ScreenshotFile = {
  Png: byte[]
  Width: int
  Height: int
  Frame: int64
  Path: string voption
}

type internal ScreenshotReply =
  | ScreenshotOk of ScreenshotFile
  | ScreenshotError of AgentFailure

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

[<Struct>]
type internal StateSnapshot = { Bytes: byte[]; Frame: int64 }

type internal StateReply =
  | StateOk of StateSnapshot
  | StateError of AgentFailure

// ---------------------------------------------------------------------------
// Compile-time helpers
// ---------------------------------------------------------------------------

[<Struct>]
type internal ScreenshotEventArgs = {
  Id: int64
  Path: string voption
  Frame: int64
  Width: int
  Height: int
}

type AgentEvent =
  | StepCompleted of id: int64 * result: AgentStepResult
  | StepFailed of id: int64 * code: string * message: string
  | ScreenshotCompleted of ScreenshotEventArgs
  | ScreenshotFailed of id: int64 * message: string
  | Crash of message: string

type SseSubscriber = {
  Id: int
  Channel: Channel<AgentEvent>
  Done: TaskCompletionSource<unit>
}

module FrameStatsCompare =
  let optFloatEqual(a: float32 voption, b: float32 voption) =
    match a, b with
    | ValueNone, ValueNone -> true
    | ValueSome x, ValueSome y -> x = y
    | _ -> false

  let optInt64Equal(a: int64 voption, b: int64 voption) =
    match a, b with
    | ValueNone, ValueNone -> true
    | ValueSome x, ValueSome y -> x = y
    | _ -> false

  let equal(a: FrameStats, b: FrameStats) =
    a.FramesPerSecond = b.FramesPerSecond
    && optFloatEqual(a.DrawsPerSecond, b.DrawsPerSecond)
    && a.SimStepsPerSecond = b.SimStepsPerSecond
    && a.FrameMs = b.FrameMs
    && a.WorstFrameMs = b.WorstFrameMs
    && a.UpdateMs = b.UpdateMs
    && optFloatEqual(a.DrawMs, b.DrawMs)
    && a.AllocatedBytes = b.AllocatedBytes
    && a.Gen0Collections = b.Gen0Collections
    && a.Gen1Collections = b.Gen1Collections
    && a.Gen2Collections = b.Gen2Collections
    && a.SlowFrames = b.SlowFrames
    && a.TotalFrames = b.TotalFrames
    && optInt64Equal(a.GpuDrawCalls, b.GpuDrawCalls)
    && optInt64Equal(a.GpuPrimitives, b.GpuPrimitives)
    && optInt64Equal(a.GpuTextureBinds, b.GpuTextureBinds)

[<RequireQualifiedAccess>]
type ScreenshotPathError =
  | Empty
  | TooLong
  | Backslash
  | Colon
  | NotRelative
  | NonPrintableAscii
  | InvalidCharacter
  | EmptySegment
  | DotSegment
  | TrailingDotOrSpace
  | BlankSegment
  | ReservedDeviceName
  | MissingPngExtension
  | RootIsReparsePoint
  | RootIsNotDirectory
  | EscapesRoot
  | TraversesReparsePoint
  | SegmentIsNotDirectory
  | TargetIsReparsePoint
  | TargetIsDirectory

module ScreenshotPathError =
  let message(error: ScreenshotPathError) =
    match error with
    | ScreenshotPathError.Empty -> "The screenshot path must not be empty."
    | ScreenshotPathError.TooLong -> "The screenshot path is too long."
    | ScreenshotPathError.Backslash ->
      "The screenshot path must use forward slashes."
    | ScreenshotPathError.Colon ->
      "The screenshot path must not contain a colon."
    | ScreenshotPathError.NotRelative -> "The screenshot path must be relative."
    | ScreenshotPathError.NonPrintableAscii ->
      "The screenshot path must contain printable ASCII characters only."
    | ScreenshotPathError.InvalidCharacter ->
      "The screenshot path contains an invalid character."
    | ScreenshotPathError.EmptySegment ->
      "The screenshot path contains an empty segment."
    | ScreenshotPathError.DotSegment ->
      "The screenshot path must not contain dot or dot-dot segments."
    | ScreenshotPathError.TrailingDotOrSpace ->
      "A screenshot path segment must not end with a dot or a space."
    | ScreenshotPathError.BlankSegment ->
      "A screenshot path segment must not be blank."
    | ScreenshotPathError.ReservedDeviceName ->
      "The screenshot path uses a reserved device name."
    | ScreenshotPathError.MissingPngExtension ->
      "The screenshot path must end with .png."
    | ScreenshotPathError.RootIsReparsePoint ->
      "The screenshot root must not be a reparse point."
    | ScreenshotPathError.RootIsNotDirectory ->
      "The screenshot root must be a directory."
    | ScreenshotPathError.EscapesRoot ->
      "The screenshot path escapes the screenshot root."
    | ScreenshotPathError.TraversesReparsePoint ->
      "The screenshot path must not traverse a reparse point."
    | ScreenshotPathError.SegmentIsNotDirectory ->
      "A screenshot path segment is not a directory."
    | ScreenshotPathError.TargetIsReparsePoint ->
      "The screenshot path must not target a reparse point."
    | ScreenshotPathError.TargetIsDirectory ->
      "The screenshot path must target a file name."

[<RequireQualifiedAccess>]
type ScreenshotWriteError =
  | InvalidPath of ScreenshotPathError
  | NoDirectory
  | WriteFailed of detail: string

module ScreenshotWriteError =
  let message(error: ScreenshotWriteError) =
    match error with
    | ScreenshotWriteError.InvalidPath pathError ->
      ScreenshotPathError.message pathError
    | ScreenshotWriteError.NoDirectory ->
      "The screenshot path has no directory."
    | ScreenshotWriteError.WriteFailed _ ->
      "The screenshot file could not be written."

  let detail(error: ScreenshotWriteError) =
    match error with
    | ScreenshotWriteError.InvalidPath pathError ->
      ScreenshotPathError.message pathError
    | ScreenshotWriteError.NoDirectory ->
      "The screenshot path has no directory."
    | ScreenshotWriteError.WriteFailed detail -> detail

module AgentPaths =
  let pathComparison =
    if OperatingSystem.IsWindows() then
      StringComparison.OrdinalIgnoreCase
    else
      StringComparison.Ordinal

  let isReparse(path: string) =
    try
      File.GetAttributes(path).HasFlag FileAttributes.ReparsePoint
    with
    | :? FileNotFoundException
    | :? DirectoryNotFoundException -> false

  let reservedDeviceNames =
    let names = HashSet<string>(StringComparer.OrdinalIgnoreCase)

    for name in [ "CON"; "PRN"; "AUX"; "NUL" ] do
      names.Add name |> ignore

    for index in 1..9 do
      names.Add($"COM{index}") |> ignore
      names.Add($"LPT{index}") |> ignore

    names

  let rootPrefix(root: string) =
    if root.EndsWith(string Path.DirectorySeparatorChar) then
      root
    else
      root + string Path.DirectorySeparatorChar

  let inline isPrintableAscii(c: char) = c >= ' ' && c <= '~'

  let inline isInvalidPathCharacter(c: char) =
    c = '"' || c = '<' || c = '>' || c = '|' || c = '?' || c = '*'

  let isPlainRelative(raw: string) =
    not(raw.StartsWith("/", StringComparison.Ordinal))
    && not(raw.EndsWith("/", StringComparison.Ordinal))
    && not(Path.IsPathRooted raw)

  let validateSyntax(raw: string) : Result<unit, ScreenshotPathError> =
    if String.IsNullOrEmpty raw then
      Error ScreenshotPathError.Empty
    elif raw.Length > 240 then
      Error ScreenshotPathError.TooLong
    elif raw.Contains '\\' then
      Error ScreenshotPathError.Backslash
    elif raw.Contains ':' then
      Error ScreenshotPathError.Colon
    elif not(isPlainRelative raw) then
      Error ScreenshotPathError.NotRelative
    elif not(String.forall isPrintableAscii raw) then
      Error ScreenshotPathError.NonPrintableAscii
    elif String.exists isInvalidPathCharacter raw then
      Error ScreenshotPathError.InvalidCharacter
    else
      Ok()

  let validateSegment(segment: string) : Result<unit, ScreenshotPathError> =
    if segment.Length = 0 then
      Error ScreenshotPathError.EmptySegment
    elif segment = "." || segment = ".." then
      Error ScreenshotPathError.DotSegment
    elif
      segment.EndsWith(".", StringComparison.Ordinal)
      || segment.EndsWith(" ", StringComparison.Ordinal)
    then
      Error ScreenshotPathError.TrailingDotOrSpace
    elif segment.Trim().Length = 0 then
      Error ScreenshotPathError.BlankSegment
    else
      let dot = segment.IndexOf '.'

      let stem =
        (if dot >= 0 then segment.Substring(0, dot) else segment).Trim()

      if reservedDeviceNames.Contains stem then
        Error ScreenshotPathError.ReservedDeviceName
      else
        Ok()

  let validateSegments(segments: string[]) : Result<unit, ScreenshotPathError> =
    match
      segments
      |> Array.tryPick(fun segment ->
        match validateSegment segment with
        | Ok() -> None
        | Error error -> Some error)
    with
    | Some error -> Error error
    | None -> Ok()

  let validatePngName(segments: string[]) : Result<unit, ScreenshotPathError> =
    let last = segments[segments.Length - 1]

    if
      last.Length <= 4
      || not(last.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
    then
      Error ScreenshotPathError.MissingPngExtension
    else
      Ok()

  let validateRoot(root: string) : Result<unit, ScreenshotPathError> =
    if Directory.Exists root && isReparse root then
      Error ScreenshotPathError.RootIsReparsePoint
    elif File.Exists root then
      Error ScreenshotPathError.RootIsNotDirectory
    else
      Ok()

  let validateExistingTarget(full: string) : Result<unit, ScreenshotPathError> =
    if File.Exists full && isReparse full then
      Error ScreenshotPathError.TargetIsReparsePoint
    elif Directory.Exists full then
      Error ScreenshotPathError.TargetIsDirectory
    else
      Ok()

  let validateParentSegments
    (root: string, segments: string[], full: string)
    : Result<unit, ScreenshotPathError> =
    let mutable error: ScreenshotPathError option = None
    let mutable current = root

    for index = 0 to segments.Length - 2 do
      if error.IsNone then
        current <- Path.Combine(current, segments[index])

        if Directory.Exists current then
          if isReparse current then
            error <- Some ScreenshotPathError.TraversesReparsePoint
        elif File.Exists current then
          error <- Some ScreenshotPathError.SegmentIsNotDirectory

    match error with
    | Some error -> Error error
    | None -> validateExistingTarget full

  let resolveFullPath(root: string, raw: string) =
    Path.GetFullPath(
      Path.Combine(root, raw.Replace('/', Path.DirectorySeparatorChar))
    )

  let validate
    (root: string, raw: string)
    : Result<string, ScreenshotPathError> = AgentResult.agentResult {
    do! validateSyntax raw
    let segments = raw.Split([| '/' |], StringSplitOptions.None)
    do! validateSegments segments
    do! validatePngName segments
    do! validateRoot root
    let full = resolveFullPath(root, raw)

    do!
      if not(full.StartsWith(rootPrefix root, pathComparison)) then
        Error ScreenshotPathError.EscapesRoot
      else
        Ok()

    do! validateParentSegments(root, segments, full)
    return full
  }

  let normalizeRoot(root: string) =
    Path.TrimEndingDirectorySeparator(Path.GetFullPath root)

  let ensureRootDirectory(root: string) : Result<unit, ScreenshotPathError> =
    if Directory.Exists root then
      if isReparse root then
        Error ScreenshotPathError.RootIsReparsePoint
      else
        Ok()
    elif File.Exists root then
      Error ScreenshotPathError.RootIsNotDirectory
    else
      Directory.CreateDirectory root |> ignore

      if isReparse root then
        Error ScreenshotPathError.RootIsReparsePoint
      else
        Ok()

  let relativeDirectory(normalizedRoot: string, directory: string) =
    if directory.Length > normalizedRoot.Length then
      directory
        .Substring(normalizedRoot.Length)
        .TrimStart(Path.DirectorySeparatorChar)
    else
      ""

  let splitDirectory(relative: string) =
    if String.IsNullOrEmpty relative then
      Array.empty
    else
      relative.Split(
        [| Path.DirectorySeparatorChar |],
        StringSplitOptions.RemoveEmptyEntries
      )

  let ensureDirectoryChain
    (normalizedRoot: string, directory: string)
    : Result<unit, ScreenshotPathError> =
    let mutable error: ScreenshotPathError option = None
    let mutable current = normalizedRoot

    for segment in splitDirectory(relativeDirectory(normalizedRoot, directory)) do
      if error.IsNone then
        current <- Path.Combine(current, segment)

        if Directory.Exists current then
          if isReparse current then
            error <- Some ScreenshotPathError.TraversesReparsePoint
        elif File.Exists current then
          error <- Some ScreenshotPathError.SegmentIsNotDirectory
        else
          Directory.CreateDirectory current |> ignore

          if isReparse current then
            error <- Some ScreenshotPathError.TraversesReparsePoint

    match error with
    | Some error -> Error error
    | None -> Ok()

  let tryDeleteTemporary(path: string) =
    try
      if File.Exists path then
        File.Delete path
    with
    | :? IOException
    | :? UnauthorizedAccessException -> ()

  let writeTemporaryFile
    (full: string, png: byte[])
    : Result<unit, ScreenshotWriteError> =
    let parent = Path.GetDirectoryName full

    let temporary =
      Path.Combine(parent, $".{Path.GetFileName full}.{Guid.NewGuid():N}.tmp")

    try
      File.WriteAllBytes(temporary, png)
      File.Move(temporary, full, true)
      Ok()
    with
    | :? IOException as ex ->
      tryDeleteTemporary temporary
      Error(ScreenshotWriteError.WriteFailed ex.Message)
    | :? UnauthorizedAccessException as ex ->
      tryDeleteTemporary temporary
      Error(ScreenshotWriteError.WriteFailed ex.Message)

  let writeAtomic
    (root: string, full: string, png: byte[])
    : Result<unit, ScreenshotWriteError> =
    try
      let normalizedRoot = normalizeRoot root
      let directory = Path.GetDirectoryName full

      if String.IsNullOrEmpty directory then
        Error ScreenshotWriteError.NoDirectory
      elif not(full.StartsWith(rootPrefix normalizedRoot, pathComparison)) then
        Error(ScreenshotWriteError.InvalidPath ScreenshotPathError.EscapesRoot)
      else
        AgentResult.agentResult {
          do!
            ensureRootDirectory normalizedRoot
            |> Result.mapError ScreenshotWriteError.InvalidPath

          do!
            ensureDirectoryChain(normalizedRoot, directory)
            |> Result.mapError ScreenshotWriteError.InvalidPath

          do!
            validateExistingTarget full
            |> Result.mapError ScreenshotWriteError.InvalidPath

          return! writeTemporaryFile(full, png)
        }
    with
    | :? IOException as ex -> Error(ScreenshotWriteError.WriteFailed ex.Message)
    | :? UnauthorizedAccessException as ex ->
      Error(ScreenshotWriteError.WriteFailed ex.Message)
    | :? ArgumentException as ex ->
      Error(ScreenshotWriteError.WriteFailed ex.Message)
    | :? NotSupportedException as ex ->
      Error(ScreenshotWriteError.WriteFailed ex.Message)
    | :? System.Security.SecurityException as ex ->
      Error(ScreenshotWriteError.WriteFailed ex.Message)

[<Struct>]
type AgentStatsSnapshot = {
  Frame: int64
  TotalTimeMs: float
  Paused: bool
  Width: int
  Height: int
  StepInFlight: bool
  Profiler: FrameStats voption
}

[<Struct>]
type ScreenshotResultArgs = {
  Id: int64
  Path: string
  Frame: int64
  Width: int
  Height: int
}

module AgentJson =
  let bytes(write: Utf8JsonWriter -> unit) : byte[] =
    let buffer = ArrayBufferWriter<byte>()
    let writer = new Utf8JsonWriter(buffer, JsonWriterOptions())

    try
      write writer
      writer.Flush()
    finally
      writer.Dispose()

    buffer.WrittenSpan.ToArray()

  let inline writeOkFields(writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteEndObject()

  let inline writeErrorFields
    (code: string, message: string)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", false)
    writer.WriteString("error", code)
    writer.WriteString("message", message)
    writer.WriteEndObject()

  let errorBytes(code: string, message: string) =
    bytes(writeErrorFields(code, message))

  let inline writeFloat
    (name: string, value: float32)
    (writer: Utf8JsonWriter)
    =
    writer.WritePropertyName name

    if Single.IsFinite value then
      writer.WriteNumberValue(value: float32)
    else
      writer.WriteNullValue()

  let inline writeOptionalFloat
    (name: string, value: float32 voption)
    (writer: Utf8JsonWriter)
    =
    match value with
    | ValueSome v -> writer |> writeFloat(name, v)
    | ValueNone ->
      writer.WritePropertyName name
      writer.WriteNullValue()

  let inline writeOptionalInt64
    (name: string, value: int64 voption)
    (writer: Utf8JsonWriter)
    =
    writer.WritePropertyName name

    match value with
    | ValueSome v -> writer.WriteNumberValue(v: int64)
    | ValueNone -> writer.WriteNullValue()

  let writeProfiler (stats: FrameStats) (writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer |> writeFloat("framesPerSecond", stats.FramesPerSecond)
    writer |> writeOptionalFloat("drawsPerSecond", stats.DrawsPerSecond)
    writer |> writeFloat("simStepsPerSecond", stats.SimStepsPerSecond)
    writer |> writeFloat("frameMs", stats.FrameMs)
    writer |> writeFloat("worstFrameMs", stats.WorstFrameMs)
    writer |> writeFloat("updateMs", stats.UpdateMs)
    writer |> writeOptionalFloat("drawMs", stats.DrawMs)
    writer.WriteNumber("allocatedBytes", stats.AllocatedBytes)
    writer.WriteNumber("gen0Collections", stats.Gen0Collections)
    writer.WriteNumber("gen1Collections", stats.Gen1Collections)
    writer.WriteNumber("gen2Collections", stats.Gen2Collections)
    writer.WriteNumber("slowFrames", stats.SlowFrames)
    writer.WriteNumber("totalFrames", stats.TotalFrames)
    writer |> writeOptionalInt64("gpuDrawCalls", stats.GpuDrawCalls)
    writer |> writeOptionalInt64("gpuPrimitives", stats.GpuPrimitives)
    writer |> writeOptionalInt64("gpuTextureBinds", stats.GpuTextureBinds)
    writer.WriteEndObject()

  let writeStats (snapshot: AgentStatsSnapshot) (writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer.WriteNumber("frame", snapshot.Frame)
    writer.WriteNumber("totalTimeMs", snapshot.TotalTimeMs)
    writer.WriteBoolean("paused", snapshot.Paused)
    writer.WriteNumber("width", snapshot.Width)
    writer.WriteNumber("height", snapshot.Height)
    writer.WriteBoolean("stepInFlight", snapshot.StepInFlight)
    writer.WritePropertyName "profiler"

    match snapshot.Profiler with
    | ValueSome stats -> writer |> writeProfiler stats
    | ValueNone -> writer.WriteNullValue()

    writer.WriteEndObject()

  let writeStepResult
    (id: int64, result: AgentStepResult)
    (writer: Utf8JsonWriter)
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

  let writeStepFailed
    (id: int64, code: string, message: string)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteNumber("id", id)
    writer.WriteBoolean("ok", false)
    writer.WriteString("error", code)
    writer.WriteString("message", message)
    writer.WriteEndObject()

  let writeScreenshotEvent
    (eventArgs: ScreenshotEventArgs)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteNumber("id", eventArgs.Id)

    match eventArgs.Path with
    | ValueSome value -> writer.WriteString("path", value)
    | ValueNone -> writer.WriteNull("path")

    writer.WriteNumber("frame", eventArgs.Frame)
    writer.WriteNumber("width", eventArgs.Width)
    writer.WriteNumber("height", eventArgs.Height)
    writer.WriteEndObject()

  let writeScreenshotResult
    (args: ScreenshotResultArgs)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteNumber("id", args.Id)
    writer.WriteString("path", args.Path)
    writer.WriteNumber("frame", args.Frame)
    writer.WriteNumber("width", args.Width)
    writer.WriteNumber("height", args.Height)
    writer.WriteEndObject()

  let writeScreenshotFailed
    (id: int64, message: string)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteNumber("id", id)
    writer.WriteBoolean("ok", false)
    writer.WriteString("error", "screenshot_failed")
    writer.WriteString("message", message)
    writer.WriteEndObject()

  let writeDriver
    (driverToken: string, ttlSeconds: int)
    (writer: Utf8JsonWriter)
    =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteString("driverToken", driverToken)
    writer.WriteNumber("ttlSeconds", ttlSeconds)
    writer.WriteEndObject()

  let inline writeAccepted (id: int64) (writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer.WriteBoolean("ok", true)
    writer.WriteNumber("id", id)
    writer.WriteEndObject()

  let inline writeCrash (message: string) (writer: Utf8JsonWriter) =
    writer.WriteStartObject()
    writer.WriteString("message", message)
    writer.WriteEndObject()

module AgentEvents =
  let format(event: AgentEvent) : string =
    let eventName, json =
      match event with
      | StepCompleted(id, result) ->
        "step", AgentJson.bytes(AgentJson.writeStepResult(id, result))
      | StepFailed(id, code, message) ->
        "step", AgentJson.bytes(AgentJson.writeStepFailed(id, code, message))
      | ScreenshotCompleted eventArgs ->
        "screenshot", AgentJson.bytes(AgentJson.writeScreenshotEvent eventArgs)
      | ScreenshotFailed(id, message) ->
        "screenshot",
        AgentJson.bytes(AgentJson.writeScreenshotFailed(id, message))
      | Crash message -> "crash", AgentJson.bytes(AgentJson.writeCrash message)

    let data = Encoding.UTF8.GetString json
    $"event: {eventName}\ndata: {data}\n\n"

[<Struct>]
type StepQuery = {
  Frames: int
  Dt: TimeSpan
  IsAsync: bool
}

[<RequireQualifiedAccess>]
type AgentQueryError =
  | DuplicateParameter of name: string
  | InvalidEncoding
  | InvalidBoolean of name: string
  | InvalidFrames
  | InvalidDelta

module AgentQueryError =
  let message(error: AgentQueryError) =
    match error with
    | AgentQueryError.DuplicateParameter name ->
      $"Duplicate query parameter '{name}'."
    | AgentQueryError.InvalidEncoding ->
      "The query string has invalid encoding."
    | AgentQueryError.InvalidBoolean name ->
      $"The {name} parameter must be 1, 0, true, or false."
    | AgentQueryError.InvalidFrames ->
      "The frames parameter must be an integer from 1 to 600."
    | AgentQueryError.InvalidDelta ->
      "The dt parameter must be a finite number greater than 0 and at most 1.0."

module AgentQuery =
  let hexValue(c: char) =
    if c >= '0' && c <= '9' then int c - int '0'
    elif c >= 'a' && c <= 'f' then int c - int 'a' + 10
    elif c >= 'A' && c <= 'F' then int c - int 'A' + 10
    else -1

  let writeUtf8Character(destination: byte[], offset: int, c: char) =
    let code = int c

    if code < 0x800 then
      destination[offset] <- byte(0xC0 ||| (code >>> 6))
      destination[offset + 1] <- byte(0x80 ||| (code &&& 0x3F))
      offset + 2
    else
      destination[offset] <- byte(0xE0 ||| (code >>> 12))
      destination[offset + 1] <- byte(0x80 ||| ((code >>> 6) &&& 0x3F))
      destination[offset + 2] <- byte(0x80 ||| (code &&& 0x3F))
      offset + 3

  let decode(text: ReadOnlySpan<char>) : string option =
    let buffer = ArrayPool<byte>.Shared.Rent(max 1 (text.Length * 3))

    try
      let mutable valid = true
      let mutable index = 0
      let mutable count = 0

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
              buffer[count] <- byte((high <<< 4) ||| low)
              count <- count + 1
              index <- index + 3
        elif c = '+' then
          buffer[count] <- byte ' '
          count <- count + 1
          index <- index + 1
        elif int c < 128 then
          buffer[count] <- byte c
          count <- count + 1
          index <- index + 1
        elif not(Char.IsSurrogate c) then
          count <- writeUtf8Character(buffer, count, c)
          index <- index + 1
        else
          valid <- false

      if valid then
        Some(Encoding.UTF8.GetString(buffer.AsSpan(0, count)))
      else
        None
    finally
      ArrayPool<byte>.Shared.Return buffer

  let parse
    (rawQuery: string)
    : Result<Dictionary<string, string>, AgentQueryError> =
    let values = Dictionary<string, string>(StringComparer.Ordinal)

    if String.IsNullOrEmpty rawQuery then
      Ok values
    else
      let mutable error: AgentQueryError option = None
      let raw = rawQuery.AsSpan()
      let mutable offset = 0

      while error.IsNone && offset < raw.Length do
        let remaining = raw.Slice offset
        let ampersand = remaining.IndexOf '&'

        let pair =
          if ampersand >= 0 then
            remaining.Slice(0, ampersand)
          else
            remaining

        let nextOffset =
          if ampersand >= 0 then
            offset + ampersand + 1
          else
            raw.Length

        if pair.Length > 0 then
          let separator = pair.IndexOf '='

          let rawKey = if separator >= 0 then pair.Slice(0, separator) else pair

          let rawValue =
            if separator >= 0 then
              pair.Slice(separator + 1)
            else
              pair.Slice(pair.Length)

          match decode rawKey with
          | None -> error <- Some AgentQueryError.InvalidEncoding
          | Some key ->
            match decode rawValue with
            | None -> error <- Some AgentQueryError.InvalidEncoding
            | Some value ->
              if key.Length = 0 then
                error <- Some AgentQueryError.InvalidEncoding
              elif values.ContainsKey key then
                error <- Some(AgentQueryError.DuplicateParameter key)
              else
                values[key] <- value

        offset <- nextOffset

      match error with
      | Some error -> Error error
      | None -> Ok values

  let tryGet(query: Dictionary<string, string>, name: string) =
    let mutable value = ""

    if query.TryGetValue(name, &value) then Some value else None

  let parseBoolValue(value: string) : bool voption =
    if
      value = "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase)
    then
      ValueSome true
    elif
      value = "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase)
    then
      ValueSome false
    else
      ValueNone

  let parseBool
    (query: Dictionary<string, string>, name: string)
    : Result<bool, AgentQueryError> =
    match tryGet(query, name) with
    | None -> Ok false
    | Some value ->
      match parseBoolValue value with
      | ValueSome parsed -> Ok parsed
      | ValueNone -> Error(AgentQueryError.InvalidBoolean name)

  let parseFrames(value: string) : Result<int, AgentQueryError> =
    match
      Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture)
    with
    | true, frames ->
      if frames >= 1 && frames <= 600 then
        Ok frames
      else
        Error AgentQueryError.InvalidFrames
    | _ -> Error AgentQueryError.InvalidFrames

  let parseDt(value: string) : Result<float, AgentQueryError> =
    let floatStyle =
      NumberStyles.AllowLeadingSign
      ||| NumberStyles.AllowDecimalPoint
      ||| NumberStyles.AllowExponent

    match Double.TryParse(value, floatStyle, CultureInfo.InvariantCulture) with
    | true, dt ->
      if Double.IsFinite dt && dt > 0.0 && dt <= 1.0 then
        Ok dt
      else
        Error AgentQueryError.InvalidDelta
    | _ -> Error AgentQueryError.InvalidDelta

  let parseStepQuery
    (query: Dictionary<string, string>)
    : Result<StepQuery, AgentQueryError> =
    let framesResult =
      match tryGet(query, "frames") with
      | None -> Ok 1
      | Some value -> parseFrames value

    let dtResult =
      match tryGet(query, "dt") with
      | None -> Ok(1.0 / 60.0)
      | Some value -> parseDt value

    match framesResult, dtResult with
    | Error error, _
    | _, Error error -> Error error
    | Ok frames, Ok dt ->
      parseBool(query, "async")
      |> Result.map(fun isAsync -> {
        Frames = frames
        Dt = TimeSpan.FromSeconds dt
        IsAsync = isAsync
      })

module AgentHttp =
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

  [<Struct>]
  type RequestLine = {
    Method: string
    Target: string
    Path: string
    Query: string
  }

  type RequestHead = {
    Method: string
    Target: string
    Path: string
    Query: string
    Headers: Dictionary<string, string>
    ContentLength: int
    ExpectContinue: bool
  }

  [<Struct>]
  type HttpResponseSpec = {
    Status: int
    ContentType: string
    Extra: (string * string) list
    Body: byte[]
  }

  [<Struct>]
  type RequestBodyArgs = {
    Stream: NetworkStream
    Client: TcpClient
    Extra: byte[]
    Length: int
    Token: CancellationToken
    IsShuttingDown: unit -> bool
  }

  let inline error(status: int, code: string, message: string) = {
    Status = status
    Code = code
    Message = message
  }

  let isTokenChar(c: char) =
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

  let parseRequestLine(line: string) : Result<RequestLine, HttpError> =
    let first = line.IndexOf ' '

    if first <= 0 then
      Error(error(400, "bad_request", "Malformed request line."))
    else
      let second = line.IndexOf(' ', first + 1)

      if second <= first + 1 then
        Error(error(400, "bad_request", "Malformed request line."))
      else
        let methodName = line.Substring(0, first)
        let target = line.Substring(first + 1, second - first - 1)
        let version = line.Substring(second + 1)

        if not(methodName |> Seq.forall isTokenChar) then
          Error(error(400, "bad_request", "Invalid request method."))
        elif version <> "HTTP/1.1" then
          Error(
            error(
              400,
              "unsupported_http_version",
              "Only HTTP/1.1 is supported."
            )
          )
        elif target.Length = 0 || target[0] <> '/' then
          Error(
            error(
              400,
              "bad_request",
              "Only origin-form request targets are supported."
            )
          )
        elif target.IndexOf '#' >= 0 then
          Error(
            error(
              400,
              "bad_request",
              "Request targets must not contain a fragment."
            )
          )
        elif not(target |> Seq.forall(fun c -> c >= '!' && c <= '~')) then
          Error(error(400, "bad_request", "Invalid request target."))
        else
          let question = target.IndexOf '?'

          let path =
            if question >= 0 then
              target.Substring(0, question)
            else
              target

          let query =
            if question >= 0 then target.Substring(question + 1) else ""

          Ok {
            Method = methodName
            Target = target
            Path = path
            Query = query
          }

  let duplicateHeaderError(name: string) =
    if name.Equals("Host", StringComparison.OrdinalIgnoreCase) then
      error(403, "forbidden", "Duplicate Host header.")
    elif name.Equals("Origin", StringComparison.OrdinalIgnoreCase) then
      error(403, "forbidden", "Duplicate Origin header.")
    elif
      name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
      || name.Equals("X-Agent-Token", StringComparison.OrdinalIgnoreCase)
    then
      error(401, "unauthorized", "Duplicate authorization header.")
    else
      error(400, "bad_request", $"Duplicate header '{name}'.")

  let parseHeaderLine
    (headers: Dictionary<string, string>, line: string)
    : Result<unit, HttpError> =
    if line[0] = ' ' || line[0] = '\t' then
      Error(error(400, "bad_request", "Folded header lines are not supported."))
    else
      let colon = line.IndexOf ':'

      if colon <= 0 then
        Error(error(400, "bad_request", "Malformed header line."))
      else
        let name = line.Substring(0, colon)
        let value = line.Substring(colon + 1).Trim([| ' '; '\t' |])

        if not(String.forall isTokenChar name) then
          Error(error(400, "bad_request", "Invalid header name."))
        elif headers.ContainsKey name then
          Error(duplicateHeaderError name)
        elif headers.Count >= 128 then
          Error(error(400, "bad_request", "Too many request headers."))
        else
          headers[name] <- value
          Ok()

  let rec readHeaderLines
    (headers: Dictionary<string, string>, lines: string[], index: int)
    : Result<unit, HttpError> =
    if index >= lines.Length then
      Error(error(400, "bad_request", "Malformed request headers."))
    else
      let line = lines[index]

      if line.Length = 0 then
        Ok()
      else
        match parseHeaderLine(headers, line) with
        | Error error -> Error error
        | Ok() -> readHeaderLines(headers, lines, index + 1)

  let parseHeaders
    (lines: string[])
    : Result<Dictionary<string, string>, HttpError> =
    let headers = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

    match readHeaderLines(headers, lines, 1) with
    | Error error -> Error error
    | Ok() ->
      if headers.ContainsKey "Transfer-Encoding" then
        Error(error(400, "bad_request", "Transfer-Encoding is not supported."))
      else
        Ok headers

  let parseContentLength
    (headers: Dictionary<string, string>)
    : Result<int, HttpError> =
    let mutable value = ""

    if not(headers.TryGetValue("Content-Length", &value)) then
      Ok 0
    elif
      value.Length = 0
      || not(String.forall (fun c -> c >= '0' && c <= '9') value)
    then
      Error(error(400, "bad_request", "Invalid Content-Length header."))
    else
      let tooLarge =
        error(413, "payload_too_large", "The request body exceeds 65536 bytes.")

      match
        Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture)
      with
      | true, length ->
        if length <= 65536L then Ok(int length) else Error tooLarge
      | _ -> Error tooLarge

  let parseExpect
    (headers: Dictionary<string, string>)
    : Result<bool, HttpError> =
    let mutable value = ""

    if not(headers.TryGetValue("Expect", &value)) then
      Ok false
    elif value.Equals("100-continue", StringComparison.OrdinalIgnoreCase) then
      Ok true
    else
      Error(
        error(
          417,
          "expectation_failed",
          "Only Expect: 100-continue is supported."
        )
      )

  let validateHeadFraming(bytes: byte[]) : Result<unit, HttpError> =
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
    | Some message -> Error(error(400, "bad_request", message))
    | None -> Ok()

  let parseHead(bytes: byte[]) : Result<RequestHead, HttpError> =
    match validateHeadFraming bytes with
    | Error error -> Error error
    | Ok() ->
      let text = Encoding.ASCII.GetString bytes

      let lines = text.Split([| "\r\n" |], StringSplitOptions.None)

      if lines.Length < 3 then
        Error(error(400, "bad_request", "Malformed request headers."))
      else
        AgentResult.agentResult {
          let! line = parseRequestLine lines[0]
          let! headers = parseHeaders lines
          let! contentLength = parseContentLength headers
          let! expectContinue = parseExpect headers

          return {
            Method = line.Method
            Target = line.Target
            Path = line.Path
            Query = line.Query
            Headers = headers
            ContentLength = contentLength
            ExpectContinue = expectContinue
          }
        }

  let readHeaderBlock
    (stream: NetworkStream, ct: CancellationToken, isShuttingDown: unit -> bool)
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

  let readBody(args: RequestBodyArgs) : Task<Result<byte[], HttpError>> = task {
    try
      if args.Extra.Length > args.Length then
        return
          Error(
            error(400, "bad_request", "Pipelined requests are not supported.")
          )
      else
        let body = Array.zeroCreate<byte> args.Length
        Buffer.BlockCopy(args.Extra, 0, body, 0, args.Extra.Length)
        let mutable offset = args.Extra.Length
        let mutable eof = false

        while offset < args.Length && not eof do
          let! read =
            args.Stream.ReadAsync(
              body,
              offset,
              args.Length - offset,
              args.Token
            )

          if read <= 0 then eof <- true else offset <- offset + read

        if eof then
          return
            Error(error(400, "bad_request", "The request body ended early."))
        elif args.Client.Available > 0 then
          return
            Error(
              error(400, "bad_request", "Pipelined requests are not supported.")
            )
        else
          return Ok body
    with
    | :? OperationCanceledException ->
      if args.IsShuttingDown() then
        return
          Error(
            error(503, "shutting_down", "The agent server is shutting down.")
          )
      else
        return
          Error(
            error(
              408,
              "request_timeout",
              "Timed out while reading the request body."
            )
          )
    | :? IOException
    | :? SocketException
    | :? ObjectDisposedException ->
      return
        Error(error(400, "bad_request", "Could not read the request body."))
  }

  let reasonPhrase(status: int) =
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

  let buildResponse(spec: HttpResponseSpec) : byte[] =
    let builder = StringBuilder()

    builder
      .Append("HTTP/1.1 ")
      .Append(spec.Status)
      .Append(' ')
      .Append(reasonPhrase spec.Status)
      .Append("\r\n")
    |> ignore

    if not(String.IsNullOrEmpty spec.ContentType) then
      builder.Append("Content-Type: ").Append(spec.ContentType).Append("\r\n")
      |> ignore

    builder.Append("Content-Length: ").Append(spec.Body.Length).Append("\r\n")
    |> ignore

    builder.Append("Cache-Control: no-store\r\n") |> ignore
    builder.Append("Connection: close\r\n") |> ignore

    for name, value in spec.Extra do
      builder.Append(name).Append(": ").Append(value).Append("\r\n") |> ignore

    builder.Append("\r\n") |> ignore
    let head = Encoding.ASCII.GetBytes(builder.ToString())
    let response = Array.zeroCreate<byte>(head.Length + spec.Body.Length)
    Buffer.BlockCopy(head, 0, response, 0, head.Length)
    Buffer.BlockCopy(spec.Body, 0, response, head.Length, spec.Body.Length)
    response

[<RequireQualifiedAccess>]
type AgentInputError =
  | NotAnObject
  | DuplicateField of name: string
  | UnknownField of name: string
  | RequiredField of name: string
  | FieldNotString of name: string
  | FieldNotNumber of name: string
  | FieldOutOfRange of name: string
  | FieldNotFinite of name: string
  | CoordinateOutOfRange of name: string
  | SlotOutOfRange
  | UnknownKey of name: string
  | UnknownMouseButton of name: string
  | UnknownGamepadButton of name: string
  | AnalogOutOfRange of name: string * minimum: float32 * maximum: float32
  | UnknownInputType of name: string
  | EmptyBatch
  | InvalidBodyKind
  | InvalidJson

module AgentInputError =
  let message(error: AgentInputError) =
    match error with
    | AgentInputError.NotAnObject ->
      "Each input operation must be a JSON object."
    | AgentInputError.DuplicateField name -> $"Duplicate field '{name}'."
    | AgentInputError.UnknownField name -> $"Unknown field '{name}'."
    | AgentInputError.RequiredField name -> $"Field '{name}' is required."
    | AgentInputError.FieldNotString name -> $"Field '{name}' must be a string."
    | AgentInputError.FieldNotNumber name -> $"Field '{name}' must be a number."
    | AgentInputError.FieldOutOfRange name -> $"Field '{name}' is out of range."
    | AgentInputError.FieldNotFinite name ->
      $"Field '{name}' must be a finite number."
    | AgentInputError.CoordinateOutOfRange name ->
      $"Field '{name}' is outside the allowed coordinate range."
    | AgentInputError.SlotOutOfRange ->
      "Field 'slot' must be an integer from 0 to 3."
    | AgentInputError.UnknownKey name -> $"Unknown key name '{name}'."
    | AgentInputError.UnknownMouseButton name ->
      $"Unknown mouse button name '{name}'."
    | AgentInputError.UnknownGamepadButton name ->
      $"Unknown gamepad button name '{name}'."
    | AgentInputError.AnalogOutOfRange(name, minimum, maximum) ->
      $"Field '{name}' must be between {minimum} and {maximum}."
    | AgentInputError.UnknownInputType name -> $"Unknown input type '{name}'."
    | AgentInputError.EmptyBatch -> "The input batch must not be empty."
    | AgentInputError.InvalidBodyKind ->
      "The input body must be a JSON object or an array of objects."
    | AgentInputError.InvalidJson -> "The request body is not valid JSON."

[<Struct>]
type AnalogField = {
  Name: string
  Minimum: float32
  Maximum: float32
}

module AgentInput =
  let collect
    (element: JsonElement)
    : Result<Dictionary<string, JsonElement>, AgentInputError> =
    if element.ValueKind <> JsonValueKind.Object then
      Error AgentInputError.NotAnObject
    else
      let properties = Dictionary<string, JsonElement>(StringComparer.Ordinal)
      let mutable error: AgentInputError option = None

      for property in element.EnumerateObject() do
        if error.IsNone then
          if properties.ContainsKey property.Name then
            error <- Some(AgentInputError.DuplicateField property.Name)
          else
            properties[property.Name] <- property.Value

      match error with
      | Some error -> Error error
      | None -> Ok properties

  let validateFields
    (properties: Dictionary<string, JsonElement>, allowed: string list)
    : Result<unit, AgentInputError> =
    let allowedSet = HashSet<string>(allowed, StringComparer.Ordinal)
    let mutable error: AgentInputError option = None

    for key in properties.Keys do
      if error.IsNone && not(allowedSet.Contains key) then
        error <- Some(AgentInputError.UnknownField key)

    match error with
    | Some error -> Error error
    | None -> Ok()

  let getString
    (properties: Dictionary<string, JsonElement>, name: string)
    : Result<string, AgentInputError> =
    let mutable element = Unchecked.defaultof<JsonElement>

    if not(properties.TryGetValue(name, &element)) then
      Error(AgentInputError.RequiredField name)
    elif element.ValueKind = JsonValueKind.String then
      match element.GetString() with
      | null -> Error(AgentInputError.FieldNotString name)
      | value -> Ok value
    else
      Error(AgentInputError.FieldNotString name)

  let finiteNumber
    (name: string, element: JsonElement)
    : Result<float32, AgentInputError> =
    if element.ValueKind <> JsonValueKind.Number then
      Error(AgentInputError.FieldNotNumber name)
    else
      let mutable value = 0.0

      if element.TryGetDouble(&value) && Double.IsFinite value then
        let single = float32 value

        if Single.IsFinite single then
          Ok single
        else
          Error(AgentInputError.FieldOutOfRange name)
      else
        Error(AgentInputError.FieldNotFinite name)

  let coordinateElement
    (name: string, element: JsonElement)
    : Result<float32, AgentInputError> =
    match finiteNumber(name, element) with
    | Error error -> Error error
    | Ok value ->
      if abs value <= 1_000_000f then
        Ok value
      else
        Error(AgentInputError.CoordinateOutOfRange name)

  let requiredCoordinate
    (properties: Dictionary<string, JsonElement>, name: string)
    : Result<float32, AgentInputError> =
    let mutable element = Unchecked.defaultof<JsonElement>

    if not(properties.TryGetValue(name, &element)) then
      Error(AgentInputError.RequiredField name)
    else
      coordinateElement(name, element)

  let optionalCoordinate
    (properties: Dictionary<string, JsonElement>, name: string)
    : Result<float32 voption, AgentInputError> =
    let mutable element = Unchecked.defaultof<JsonElement>

    if not(properties.TryGetValue(name, &element)) then
      Ok ValueNone
    else
      coordinateElement(name, element) |> Result.map ValueSome

  let getSlot
    (properties: Dictionary<string, JsonElement>)
    : Result<int, AgentInputError> =
    let mutable element = Unchecked.defaultof<JsonElement>

    if not(properties.TryGetValue("slot", &element)) then
      Error(AgentInputError.RequiredField "slot")
    elif element.ValueKind <> JsonValueKind.Number then
      Error AgentInputError.SlotOutOfRange
    else
      let mutable slot = 0

      if element.TryGetInt32(&slot) && slot >= 0 && slot <= 3 then
        Ok slot
      else
        Error AgentInputError.SlotOutOfRange

  let getKey
    (properties: Dictionary<string, JsonElement>)
    : Result<KeyCode, AgentInputError> = AgentResult.agentResult {
    let! name = getString(properties, "key")

    match KeyCode.tryParse name with
    | ValueSome key -> return key
    | ValueNone -> return! Error(AgentInputError.UnknownKey name)
  }

  let getMouseButton
    (properties: Dictionary<string, JsonElement>)
    : Result<MouseButtonCode, AgentInputError> = AgentResult.agentResult {
    let! name = getString(properties, "button")

    match MouseButtonCode.tryParse name with
    | ValueSome button -> return button
    | ValueNone -> return! Error(AgentInputError.UnknownMouseButton name)
  }

  let getGamepadButton
    (properties: Dictionary<string, JsonElement>)
    : Result<GamepadButtonCode, AgentInputError> = AgentResult.agentResult {
    let! name = getString(properties, "button")

    match GamepadButtonCode.tryParse name with
    | ValueSome button -> return button
    | ValueNone -> return! Error(AgentInputError.UnknownGamepadButton name)
  }

  let optionalAnalog
    (properties: Dictionary<string, JsonElement>, field: AnalogField)
    : Result<float32, AgentInputError> =
    let mutable element = Unchecked.defaultof<JsonElement>

    if not(properties.TryGetValue(field.Name, &element)) then
      Ok 0f
    else
      match finiteNumber(field.Name, element) with
      | Error error -> Error error
      | Ok value ->
        if value >= field.Minimum && value <= field.Maximum then
          Ok value
        else
          Error(
            AgentInputError.AnalogOutOfRange(
              field.Name,
              field.Minimum,
              field.Maximum
            )
          )

  let parseKeyOp
    (
      properties: Dictionary<string, JsonElement>,
      make: KeyCode -> InputOverlayOp
    ) = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "key" ])
    let! key = getKey properties
    return make key
  }

  let parseButtonOp
    (
      properties: Dictionary<string, JsonElement>,
      make: MouseButtonCode -> InputOverlayOp
    ) = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "button" ])
    let! button = getMouseButton properties
    return make button
  }

  let parseCoordinatePair
    (
      properties: Dictionary<string, JsonElement>,
      make: float32 -> float32 -> InputOverlayOp
    ) = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "x"; "y" ])
    let! x = requiredCoordinate(properties, "x")
    let! y = requiredCoordinate(properties, "y")
    return make x y
  }

  let parseMouseMoveDeltaOp
    (properties: Dictionary<string, JsonElement>)
    : Result<InputOverlayOp, AgentInputError> = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "dx"; "dy" ])
    let! dx = requiredCoordinate(properties, "dx")
    let! dy = requiredCoordinate(properties, "dy")
    return InputOverlayOp.MouseMoveDelta(dx, dy)
  }

  let parseGamepadButtonOp
    (
      properties: Dictionary<string, JsonElement>,
      make: int -> GamepadButtonCode -> InputOverlayOp
    ) = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "slot"; "button" ])
    let! slot = getSlot properties
    let! button = getGamepadButton properties
    return make slot button
  }

  let leftXField = {
    Name = "leftX"
    Minimum = -1f
    Maximum = 1f
  }

  let leftYField = {
    Name = "leftY"
    Minimum = -1f
    Maximum = 1f
  }

  let rightXField = {
    Name = "rightX"
    Minimum = -1f
    Maximum = 1f
  }

  let rightYField = {
    Name = "rightY"
    Minimum = -1f
    Maximum = 1f
  }

  let leftTriggerField = {
    Name = "leftTrigger"
    Minimum = 0f
    Maximum = 1f
  }

  let rightTriggerField = {
    Name = "rightTrigger"
    Minimum = 0f
    Maximum = 1f
  }

  let parseMouseClickOp
    (properties: Dictionary<string, JsonElement>)
    : Result<InputOverlayOp, AgentInputError> = AgentResult.agentResult {
    do! validateFields(properties, [ "type"; "button"; "x"; "y" ])

    let! button = getMouseButton properties
    let! x = optionalCoordinate(properties, "x")
    let! y = optionalCoordinate(properties, "y")
    return InputOverlayOp.MouseClick(button, x, y)
  }

  let parseGamepadAxisOp
    (properties: Dictionary<string, JsonElement>)
    : Result<InputOverlayOp, AgentInputError> = AgentResult.agentResult {
    do!
      validateFields(
        properties,
        [
          "type"
          "slot"
          "leftX"
          "leftY"
          "rightX"
          "rightY"
          "leftTrigger"
          "rightTrigger"
        ]
      )

    let! slot = getSlot properties
    let! leftX = optionalAnalog(properties, leftXField)
    let! leftY = optionalAnalog(properties, leftYField)
    let! rightX = optionalAnalog(properties, rightXField)
    let! rightY = optionalAnalog(properties, rightYField)
    let! leftTrigger = optionalAnalog(properties, leftTriggerField)
    let! rightTrigger = optionalAnalog(properties, rightTriggerField)

    let analog: GamepadAnalog = {
      LeftThumbstick = Vector2(leftX, leftY)
      RightThumbstick = Vector2(rightX, rightY)
      LeftTrigger = leftTrigger
      RightTrigger = rightTrigger
    }

    return InputOverlayOp.GamepadAxis(slot, analog)
  }

  let parseReleaseAllOp
    (properties: Dictionary<string, JsonElement>)
    : Result<InputOverlayOp, AgentInputError> = AgentResult.agentResult {
    do! validateFields(properties, [ "type" ])
    return InputOverlayOp.ReleaseAll
  }

  let parseOp(element: JsonElement) : Result<InputOverlayOp, AgentInputError> =
    AgentResult.agentResult {
      let! properties = collect element
      let! opType = getString(properties, "type")

      return!
        match opType with
        | "key_down" -> parseKeyOp(properties, InputOverlayOp.KeyDown)
        | "key_up" -> parseKeyOp(properties, InputOverlayOp.KeyUp)
        | "key_tap" -> parseKeyOp(properties, InputOverlayOp.KeyTap)
        | "mouse_move" ->
          parseCoordinatePair(
            properties,
            fun x y -> InputOverlayOp.MouseMove(x, y)
          )
        | "mouse_move_delta" -> parseMouseMoveDeltaOp properties
        | "mouse_down" -> parseButtonOp(properties, InputOverlayOp.MouseDown)
        | "mouse_up" -> parseButtonOp(properties, InputOverlayOp.MouseUp)
        | "mouse_click" -> parseMouseClickOp properties
        | "mouse_scroll" ->
          parseCoordinatePair(
            properties,
            fun x y -> InputOverlayOp.MouseScroll(x, y)
          )
        | "gamepad_down" ->
          parseGamepadButtonOp(
            properties,
            fun slot button -> InputOverlayOp.GamepadDown(slot, button)
          )
        | "gamepad_up" ->
          parseGamepadButtonOp(
            properties,
            fun slot button -> InputOverlayOp.GamepadUp(slot, button)
          )
        | "gamepad_axis" -> parseGamepadAxisOp properties
        | "release_all" -> parseReleaseAllOp properties
        | _ -> Error(AgentInputError.UnknownInputType opType)
    }

  let parse(body: byte[]) : Result<InputOverlayOp[], AgentInputError> =
    try
      use document = JsonDocument.Parse(ReadOnlyMemory<byte>(body))
      let root = document.RootElement

      if root.ValueKind = JsonValueKind.Array then
        let operations = ResizeArray<InputOverlayOp>()
        let mutable error: AgentInputError option = None
        let mutable count = 0

        for item in root.EnumerateArray() do
          if error.IsNone then
            count <- count + 1

            match parseOp item with
            | Ok operation -> operations.Add operation
            | Error parseError -> error <- Some parseError

        match error with
        | Some error -> Error error
        | None ->
          if count = 0 then
            Error AgentInputError.EmptyBatch
          else
            Ok(operations.ToArray())
      elif root.ValueKind = JsonValueKind.Object then
        parseOp root |> Result.map(fun operation -> [| operation |])
      else
        Error AgentInputError.InvalidBodyKind
    with :? JsonException ->
      Error AgentInputError.InvalidJson

// ---------------------------------------------------------------------------
// AgentServer
// ---------------------------------------------------------------------------

[<AllowNullLiteral>]
[<Sealed>]
type internal DriverLease(token: string, expiresAt: int64) =
  member _.Token = token
  member _.ExpiresAt = expiresAt

[<Struct>]
type AgentServerArgs = {
  Options: AgentOptions
  Overlay: InputOverlay voption
  HasState: bool
  Backend: string
  Runtime: string
}

[<Struct>]
type AgentFrameStats = {
  Frame: int64
  TotalTime: TimeSpan
  Paused: bool
  Width: int
  Height: int
  Profiler: FrameStats voption
}

[<Struct>]
type AgentStepCompletion = {
  Request: StepRequest
  Frame: int64
  StepsExecuted: int
  ShouldQuit: bool
  TotalTime: TimeSpan
  Paused: bool
}

[<Struct>]
type AgentScreenshotBatch = {
  Waiters: ResizeArray<ScreenshotWaiter>
  Png: byte[]
  Width: int
  Height: int
  Frame: int64
}

type internal IAgentServer =
  abstract Port: int
  abstract Token: string
  abstract BaseUrl: string
  abstract ScreenshotRoot: string
  abstract QuitRequested: bool
  abstract StartListening: unit -> unit
  abstract UpdateStats: stats: AgentFrameStats -> unit
  abstract TryDequeueControl: unit -> AgentControlMsg voption
  abstract DrainScreenshotWaiters: batch: ResizeArray<ScreenshotWaiter> -> int
  abstract CompleteScreenshots: batch: AgentScreenshotBatch -> unit

  abstract FailScreenshots:
    batch: ResizeArray<ScreenshotWaiter> * message: string -> unit

  abstract HasPendingState: bool
  abstract PendingStateWaiterCount: int
  abstract PendingScreenshotCount: int
  abstract CompleteState: body: string * frame: int64 -> unit
  abstract FailState: message: string -> unit

  abstract CompleteStep: completion: AgentStepCompletion -> unit
  abstract FailStep: request: StepRequest * message: string -> unit
  abstract PublishCrashAndFlush: message: string -> unit
  abstract Dispose: unit -> unit

type internal AgentServerState = {
  Options: AgentOptions
  Overlay: InputOverlay voption
  HasState: bool
  Listener: TcpListener
  BoundPort: int
  Token: string
  TokenBytes: byte[]
  BaseUrl: string
  ScreenshotRoot: string
  TtlSeconds: int
  TtlTicks: int64
  mutable DriverLease: DriverLease
  ControlQueue: ConcurrentQueue<AgentControlMsg>
  ShotWaiters: ConcurrentQueue<ScreenshotWaiter>
  PendingStateLock: obj
  mutable PendingState: TaskCompletionSource<StateReply> voption
  mutable PendingStateWaiters: int
  mutable PendingControl: int
  mutable ActiveShotWaiters: int
  mutable StepInFlight: int
  mutable ActiveStep: StepRequest
  mutable NextRequestId: int64
  mutable NextSubscriberId: int
  mutable NextConnectionId: int
  mutable QuitRequested: int
  mutable ShuttingDown: int
  mutable SseClosed: int
  mutable Disposed: int
  mutable Started: int
  mutable ActiveConnections: int
  mutable StatFrame: int64
  mutable StatTotalTicks: int64
  mutable StatPaused: int
  mutable StatWidth: int
  mutable StatHeight: int
  mutable LatestProfilerBox: obj
  mutable LatestProfilerValue: FrameStats voption
  Subscribers: ConcurrentDictionary<int, SseSubscriber>
  mutable SubscriberCount: int
  Connections: ConcurrentDictionary<int, Task>
  ShutdownCts: CancellationTokenSource
}

[<RequireQualifiedAccess>]
type SseWaitOutcome =
  | Available
  | Closed
  | Heartbeat

[<Struct>]
type SseStreamArgs = {
  State: AgentServerState
  Stream: NetworkStream
  Subscriber: SseSubscriber
  Token: CancellationToken
}

type ConnectionState = {
  Client: TcpClient
  mutable Stream: NetworkStream
  Server: AgentServerState
  ReadCts: CancellationTokenSource
  mutable LogMethod: string
  mutable LogPath: string
  mutable ResponseStarted: bool
  mutable Logged: bool
  mutable Counted: bool
  mutable Cleaned: int
}

type RequestContext = {
  Connection: ConnectionState
  Request: AgentHttp.RequestHead
  Query: Dictionary<string, string>
  DriverToken: string option
  IsJsonContentType: bool
  Extra: byte[]
}

[<Struct>]
type ScreenshotRequest = { Path: string voption; IsAsync: bool }

[<Struct>]
type HttpRejection = {
  Error: AgentHttp.HttpError
  ExtraHeaders: (string * string) list
}

module AgentDiscovery =
  let llmsText =
    """# Mibo Agent HTTP API

This file is static discovery and instruction text. It contains no session token,
no statistics, and no host state. Read the live port and token from the startup line.

## Start the bridge and get the session token

`Program.withAgent` and `AdaptiveProgram.withAgent` enable the bridge when the game
starts with `--agent` or `MIBO_AGENT=1` (or `true`). `withAgentOptions` starts it with
explicit options and ignores those flags.

The bridge writes one startup line when it starts:

    [Mibo.Agent] Listening on http://127.0.0.1:<port> token=<32 hex> (docs: /llms.txt)

Use the token from that line. The token is new for each run. Do not guess a token or
reuse a token from an earlier run. Log lines other than the startup line do not
contain the token.

If the game was launched without an agent-readable token, ask the user to stop it.
Then start the game yourself as a background task with stdout captured, and read the
token from that output.

### Safe file sink for the token

A host can pass `AgentOptions.Log` a thread-safe sink that writes the startup line to a
file. The bridge sends the startup line through this sink. If the host has configured a
file sink, read the token from that file. Keep the file readable only by the current
user (for example, owner-only permissions), keep it outside the repository, and never
commit it or copy it to shared logs.

## Authentication and request rules

`GET /llms.txt` (this file) needs no token. Every other route needs exactly one of:

    Authorization: Bearer <token>
    X-Agent-Token: <token>

Every request also needs `Host: 127.0.0.1:<port>` or `Host: localhost:<port>`, and
must not send an `Origin` header. The server binds 127.0.0.1 only and closes each
connection after one response. It supports HTTP/1.1 with one request per connection.
It does not support keep-alive, chunked bodies, or CONNECT. JSON routes need
`Content-Type: application/json`. Request bodies are capped at 65536 bytes. A valid
`Expect: 100-continue` request gets a `100 Continue` response.

Errors use one JSON object: {"ok":false,"error":"<code>","message":"<text>"}.

## Workflow (one-shot curl)

Set H="Authorization: Bearer <token>" and P=<port>.

1. Pause so simulation does not drift while you inspect frames:
   curl -s -H "$H" -X POST http://127.0.0.1:$P/pause
2. Send player input (single object or JSON array, returns 202 immediately):
   curl -s -H "$H" -H "Content-Type: application/json" -X POST http://127.0.0.1:$P/input -d '{"type":"key_down","key":"Right"}'
3. Advance host frames (replies after Draw):
   curl -s -H "$H" -X POST "http://127.0.0.1:$P/step?frames=30&dt=0.0166667"
4. Capture the current frame as PNG:
   curl -s -H "$H" http://127.0.0.1:$P/screenshot -o frame.png
   Or save under the host screenshot root:
   curl -s -H "$H" "http://127.0.0.1:$P/screenshot?path=frame.png"
5. Release held synthetic inputs:
   curl -s -H "$H" -H "Content-Type: application/json" -X POST http://127.0.0.1:$P/input -d '{"type":"release_all"}'

## Optional multi-client controls

- Stream step, screenshot, and crash events via SSE:
  curl -N -H "$H" http://127.0.0.1:$P/events
- Claim an exclusive driver lease (other writers get 409 Conflict; readers stay open):
  curl -s -H "$H" -X POST http://127.0.0.1:$P/driver
  Send header X-Driver-Token: <driverToken> on writes while the lease is held.
- Release the lease:
  curl -s -H "$H" -H "X-Driver-Token: <driverToken>" -X DELETE http://127.0.0.1:$P/driver

## Endpoints

- GET    /llms.txt                              (this static file; no token)
- GET    /stats                                 (frame, totalTimeMs, paused, width, height, stepInFlight, profiler)
- GET    /state                                 (serialized game state; text/plain; X-Mibo-Frame; 409 state_disabled if unset)
- GET    /events                                (SSE: step, screenshot, crash)
- GET    /screenshot[?path=<rel.png>&async=1]   (path is confined to the host screenshot root)
- POST   /input                                 (202; JSON; 409 input_disabled or driver_locked; 429 queue_full)
- POST   /pause | /resume | /quit               (202)
- POST   /step[?frames=<1..600>&dt=<sec>&async=1]
- POST   /driver | DELETE /driver

## Input types

- key_down, key_up, key_tap: {"type":"key_down","key":"<KeyCode>"}
- mouse_move: {"type":"mouse_move","x":400,"y":300}
- mouse_move_delta: {"type":"mouse_move_delta","dx":20,"dy":-10}
- mouse_down, mouse_up: {"type":"mouse_down","button":"<MouseButtonCode>"}
- mouse_click: {"type":"mouse_click","button":"<MouseButtonCode>","x":400,"y":300}
- mouse_scroll: {"type":"mouse_scroll","x":0,"y":1} (normalized wheel notches across backends)
- gamepad_down, gamepad_up: {"type":"gamepad_down","slot":0,"button":"<GamepadButtonCode>"}
- gamepad_axis: {"type":"gamepad_axis","slot":0,"leftX":0,"leftY":0,"rightX":0,"rightY":0,"leftTrigger":0,"rightTrigger":0}
- release_all: {"type":"release_all"}

A gamepad slot (0..3) is a hardware slot. Mapping slots to players is game-dependent.
Names ignore case. A key tap or mouse click schedules its release for the next input
poll. A later explicit hold cancels that release. A batch is validated before it enters
the queue. Invalid input returns 400. A full queue returns 429. `release_all` clears
synthetic state only.

## Valid names

KeyCode: A..Z, D0..D9 (or 0..9), F1..F12, Up, Down, Left, Right, Space, Enter, Escape,
  Tab, Backspace, Delete, Insert, Home, End, PageUp, PageDown, LeftShift, RightShift,
  LeftControl, RightControl, LeftAlt, RightAlt, LeftSuper, RightSuper, Grave, Minus,
  Equal, LeftBracket, RightBracket, Backslash, Semicolon, Apostrophe, Comma, Period,
  Slash, CapsLock, PrintScreen, ScrollLock, Pause, Menu, NumLock, Kp0..Kp9, KpDecimal,
  KpDivide, KpMultiply, KpSubtract, KpAdd, KpEnter, KpEqual.
MouseButtonCode: Left, Right, Middle, Extra1, Extra2, Extra3, Extra4
GamepadButtonCode: FaceUp, FaceRight, FaceDown, FaceLeft, LeftShoulder, RightShoulder,
  LeftTrigger, RightTrigger, LeftStick, RightStick, Select, Start, Home,
  DPadUp, DPadRight, DPadDown, DPadLeft
Esc is an alias for Escape. Xbox face aliases: A=FaceDown, B=FaceRight, X=FaceLeft,
Y=FaceUp.

## Rules and limits

- Send Host and no Origin on every request. Send exactly one auth header on every route
  except GET /llms.txt.
- JSON routes need Content-Type: application/json. Request bodies are capped at 65536 bytes.
- Step frames: 1..600, default 1. Step dt: finite, 0 < dt <= 1.0 seconds, default 1/60.
- Coordinates and mouse deltas must be finite and within -1000000..1000000. Gamepad sticks range -1..1;
  triggers range 0..1. Mouse scroll uses normalized wheel notch units (1 per notch on every backend;
  MonoGame scales synthetic scroll deltas to 120 per notch internally).
- A step is N host-frame advances with a constant dt. One host frame can run zero, one,
  or many fixed simulation updates. It is not a promise of N fixed simulation updates.
  The fixed-step accumulator can survive between calls.
- frame counts completed host simulation frames. Paused draws do not advance frame or
  totalTimeMs. stepsExecuted counts host frames that actually advanced.
- async=1 uses SSE and is best effort. The synchronous routes are the reliable path.
  SSE has no replay. A slow subscriber can lose events. A heartbeat is a comment line.
- With a driver lease active, writes need X-Driver-Token. Reads and screenshots do not.
  The host chooses the lease TTL. The default is 30 seconds of no valid write.
- The host chooses the screenshot root. The default is under the system temp directory,
  one directory per process. The response gives the canonical path.
- The host chooses the pending input limit. The default is 256 operations.
- ?path= accepts a simple relative ASCII path ending in .png. It rejects absolute paths,
  drive and UNC paths, backslashes, colons, dot and dot-dot segments, trailing dots or
  spaces, reserved device names, and reparse points.
- POST /input validates the entire batch before queueing. An empty batch is invalid.
- A screenshot request is served once per host frame for all waiting requests. The
  response has X-Mibo-Frame, X-Mibo-Width, and X-Mibo-Height headers when it returns PNG
  bytes. Screenshot file writes run off the game thread.
"""

module AgentServer =
  let log(state: AgentServerState, level: AgentLogLevel, message: string) =
    try
      match state.Options.Log with
      | ValueSome sink -> sink level message
      | ValueNone -> AgentLog.console(level, message)
    with _ ->
      ()

  let nextId(state: AgentServerState) =
    Interlocked.Increment(&state.NextRequestId)

  let tokenEquals(expected: string, actual: string) =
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

  let inline isLeaseActive(lease: DriverLease, now: int64) =
    not(isNull lease) && now < lease.ExpiresAt

  let checkWriteAccess
    (state: AgentServerState, driverToken: string option)
    : bool =
    let lease = Volatile.Read(&state.DriverLease)

    if not(isLeaseActive(lease, Stopwatch.GetTimestamp())) then
      true
    else
      match driverToken with
      | Some value -> tokenEquals(lease.Token, value)
      | None -> false

  let refreshWriteLease(state: AgentServerState, driverToken: string option) =
    let lease = Volatile.Read(&state.DriverLease)
    let now = Stopwatch.GetTimestamp()

    if isLeaseActive(lease, now) then
      match driverToken with
      | Some value ->
        if tokenEquals(lease.Token, value) then
          let updated = DriverLease(lease.Token, now + state.TtlTicks)

          Interlocked.CompareExchange(&state.DriverLease, updated, lease)
          |> ignore
      | None -> ()

  let claimDriver
    (state: AgentServerState, driverToken: string option)
    : string option =
    let mutable claimed = None
    let mutable retry = true

    while retry do
      let lease = Volatile.Read(&state.DriverLease)
      let now = Stopwatch.GetTimestamp()

      if not(isLeaseActive(lease, now)) then
        let newToken = RandomNumberGenerator.GetHexString(32)
        let candidate = DriverLease(newToken, now + state.TtlTicks)

        if
          Object.ReferenceEquals(
            Interlocked.CompareExchange(&state.DriverLease, candidate, lease),
            lease
          )
        then
          claimed <- Some newToken
          retry <- false
      else
        match driverToken with
        | Some value ->
          if tokenEquals(lease.Token, value) then
            let candidate = DriverLease(lease.Token, now + state.TtlTicks)

            if
              Object.ReferenceEquals(
                Interlocked.CompareExchange(
                  &state.DriverLease,
                  candidate,
                  lease
                ),
                lease
              )
            then
              claimed <- Some lease.Token
              retry <- false
          else
            retry <- false
        | None -> retry <- false

    claimed

  let releaseDriver
    (state: AgentServerState, driverToken: string option)
    : bool =
    let mutable released = false
    let mutable retry = true

    while retry do
      let lease = Volatile.Read(&state.DriverLease)

      if not(isLeaseActive(lease, Stopwatch.GetTimestamp())) then
        released <- true
        retry <- false
      else
        match driverToken with
        | Some value ->
          if tokenEquals(lease.Token, value) then
            if
              Object.ReferenceEquals(
                Interlocked.CompareExchange(
                  &state.DriverLease,
                  (null: DriverLease),
                  lease
                ),
                lease
              )
            then
              released <- true
              retry <- false
          else
            retry <- false
        | None -> retry <- false

    released

  let enqueueControl(state: AgentServerState, message: AgentControlMsg) : bool =
    let mutable reserved = false
    let mutable retry = true

    while retry do
      let current = Volatile.Read(&state.PendingControl)

      if current >= 64 then
        retry <- false
      elif
        Interlocked.CompareExchange(&state.PendingControl, current + 1, current) =
          current
      then
        state.ControlQueue.Enqueue message
        reserved <- true
        retry <- false

    reserved

  let publishEvent(state: AgentServerState, event: AgentEvent) =
    if not state.Subscribers.IsEmpty then
      for entry in state.Subscribers do
        entry.Value.Channel.Writer.TryWrite event |> ignore

  let publishScreenshot
    (state: AgentServerState, eventArgs: ScreenshotEventArgs)
    =
    if not state.Subscribers.IsEmpty then
      publishEvent(state, ScreenshotCompleted eventArgs)

  let classifyFailure(message: string) : AgentFailure option =
    match message with
    | "shutting_down" -> Some AgentFailure.ShuttingDown
    | "game_exited" -> Some AgentFailure.GameExited
    | "step_in_progress" -> Some AgentFailure.StepInProgress
    | _ -> None

  let stepFailure(state: AgentServerState, message: string) : AgentFailure =
    match classifyFailure message with
    | Some failure -> failure
    | None ->
      log(
        state,
        AgentLogLevel.Warning,
        $"[Mibo.Agent] Step request failed: {message}"
      )

      AgentFailure.StepFailed "The step request failed."

  let screenshotFailure
    (state: AgentServerState, message: string)
    : AgentFailure =
    match classifyFailure message with
    | Some failure -> failure
    | None ->
      log(
        state,
        AgentLogLevel.Warning,
        $"[Mibo.Agent] Screenshot request failed: {message}"
      )

      AgentFailure.ScreenshotFailed "The screenshot request failed."

  let stateFailure(state: AgentServerState, message: string) : AgentFailure =
    classifyFailure message
    |> Option.defaultWith(fun () ->
      log(
        state,
        AgentLogLevel.Warning,
        $"[Mibo.Agent] State request failed: {message}"
      )

      AgentFailure.StateFailed "The state request failed.")

  let completeStep(state: AgentServerState, completion: AgentStepCompletion) =
    let request = completion.Request

    if not(isNull request) && request.TryComplete() then
      Interlocked.CompareExchange(
        &state.ActiveStep,
        Unchecked.defaultof<StepRequest>,
        request
      )
      |> ignore

      Volatile.Write(&state.StepInFlight, 0)

      let result: AgentStepResult = {
        Frame = completion.Frame
        StepsExecuted = completion.StepsExecuted
        ShouldQuit = completion.ShouldQuit
        TotalTimeMs = completion.TotalTime.TotalMilliseconds
        Paused = completion.Paused
      }

      if not state.Subscribers.IsEmpty then
        publishEvent(state, StepCompleted(request.Id, result))

      request.Completion.TrySetResult(StepOk result) |> ignore

  let failStep(state: AgentServerState, request: StepRequest, message: string) =
    if not(isNull request) && request.TryComplete() then
      Interlocked.CompareExchange(
        &state.ActiveStep,
        Unchecked.defaultof<StepRequest>,
        request
      )
      |> ignore

      Volatile.Write(&state.StepInFlight, 0)
      let failure = stepFailure(state, message)

      if not state.Subscribers.IsEmpty then
        publishEvent(
          state,
          StepFailed(
            request.Id,
            AgentFailure.stepEventCode failure,
            AgentFailure.message failure
          )
        )

      request.Completion.TrySetResult(StepError failure) |> ignore

  let failScreenshots
    (
      state: AgentServerState,
      batch: ResizeArray<ScreenshotWaiter>,
      message: string
    ) =
    let failure = screenshotFailure(state, message)

    if not(isNull batch) then
      for waiter in batch do
        if not(isNull waiter) && waiter.TryComplete() then
          Interlocked.Decrement(&state.ActiveShotWaiters) |> ignore

          waiter.Completion.TrySetResult(ScreenshotError failure) |> ignore

  let takePendingState(state: AgentServerState) =
    lock state.PendingStateLock (fun () ->
      let current = state.PendingState
      state.PendingState <- ValueNone
      state.PendingStateWaiters <- 0
      current)

  let releasePendingStateWaiter
    (state: AgentServerState, pending: TaskCompletionSource<StateReply>)
    =
    lock state.PendingStateLock (fun () ->
      match state.PendingState with
      | ValueSome current when obj.ReferenceEquals(current, pending) ->
        if state.PendingStateWaiters > 0 then
          state.PendingStateWaiters <- state.PendingStateWaiters - 1
      | _ -> ())

  let failState(state: AgentServerState, message: string) =
    takePendingState state
    |> ValueOption.iter(fun pending ->
      let failure = stateFailure(state, message)
      pending.TrySetResult(StateError failure) |> ignore)

  let serializeReply(state: AgentServerState, body: string, frame: int64) =
    body
    |> Option.ofObj
    |> Option.map(fun text ->
      StateOk {
        Bytes = Encoding.UTF8.GetBytes text
        Frame = frame
      })
    |> Option.defaultWith(fun () ->
      StateError(stateFailure(state, "State serializer returned null.")))

  let completeState(state: AgentServerState, body: string, frame: int64) =
    takePendingState state
    |> ValueOption.iter(fun pending ->
      pending.TrySetResult(serializeReply(state, body, frame)) |> ignore)

  let screenshotEventArgs
    (waiter: ScreenshotWaiter, batch: AgentScreenshotBatch, path: string voption) : ScreenshotEventArgs = {
    Id = waiter.Id
    Path = path
    Frame = batch.Frame
    Width = batch.Width
    Height = batch.Height
  }

  let screenshotOkReply
    (batch: AgentScreenshotBatch, image: byte[], path: string voption)
    : ScreenshotReply =
    ScreenshotOk {
      Png = image
      Width = batch.Width
      Height = batch.Height
      Frame = batch.Frame
      Path = path
    }

  let failScreenshot
    (state: AgentServerState, waiter: ScreenshotWaiter, message: string)
    =
    waiter.Completion.TrySetResult(
      ScreenshotError(AgentFailure.ScreenshotFailed message)
    )
    |> ignore

    if not state.Subscribers.IsEmpty then
      publishEvent(state, ScreenshotFailed(waiter.Id, message))

  let writeScreenshotFile
    (
      state: AgentServerState,
      waiter: ScreenshotWaiter,
      batch: AgentScreenshotBatch
    ) =
    let image = if isNull batch.Png then Array.empty else batch.Png

    match waiter.Path with
    | ValueSome capturedPath ->
      match
        AgentPaths.writeAtomic(state.ScreenshotRoot, capturedPath, image)
      with
      | Ok() ->
        waiter.Completion.TrySetResult(
          screenshotOkReply(batch, image, ValueSome capturedPath)
        )
        |> ignore

        publishScreenshot(
          state,
          screenshotEventArgs(waiter, batch, ValueSome capturedPath)
        )
      | Error error ->
        log(
          state,
          AgentLogLevel.Warning,
          $"[Mibo.Agent] Screenshot write failed: {ScreenshotWriteError.detail error}"
        )

        failScreenshot(state, waiter, "Failed to write the screenshot file.")
    | ValueNone ->
      waiter.Completion.TrySetResult(screenshotOkReply(batch, image, ValueNone))
      |> ignore

      publishScreenshot(state, screenshotEventArgs(waiter, batch, ValueNone))

  let startScreenshotWrite
    (
      state: AgentServerState,
      waiter: ScreenshotWaiter,
      batch: AgentScreenshotBatch
    ) =
    let write = async {
      if state.ShutdownCts.IsCancellationRequested then
        failScreenshot(state, waiter, "The agent server is shutting down.")
      else
        writeScreenshotFile(state, waiter, batch)
    }

    Async.StartWithContinuations(
      write,
      ignore,
      (fun ex ->
        log(
          state,
          AgentLogLevel.Warning,
          $"[Mibo.Agent] Screenshot write failed: {ex.Message}"
        )

        failScreenshot(state, waiter, "The screenshot request failed.")),
      (fun _ ->
        failScreenshot(state, waiter, "The agent server is shutting down.")),
      state.ShutdownCts.Token
    )

  let completeScreenshots
    (state: AgentServerState, batch: AgentScreenshotBatch)
    =
    if not(isNull batch.Waiters) then
      for waiter in batch.Waiters do
        if not(isNull waiter) && waiter.TryComplete() then
          Interlocked.Decrement(&state.ActiveShotWaiters) |> ignore

          match waiter.Path with
          | ValueSome _ -> startScreenshotWrite(state, waiter, batch)
          | ValueNone ->
            let image = if isNull batch.Png then Array.empty else batch.Png

            waiter.Completion.TrySetResult(
              screenshotOkReply(batch, image, ValueNone)
            )
            |> ignore

            publishScreenshot(
              state,
              screenshotEventArgs(waiter, batch, ValueNone)
            )

  let tryRegisterSse(state: AgentServerState) : SseSubscriber option =
    let mutable result = None
    let mutable retry = true

    while retry do
      let current = Volatile.Read(&state.SubscriberCount)

      if Volatile.Read(&state.SseClosed) <> 0 || current >= 16 then
        retry <- false
      elif
        Interlocked.CompareExchange(
          &state.SubscriberCount,
          current + 1,
          current
        )
          =
          current
      then
        let id = Interlocked.Increment(&state.NextSubscriberId)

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

        state.Subscribers[id] <- subscriber
        result <- Some subscriber
        retry <- false

    result

  let unregisterSse(state: AgentServerState, subscriber: SseSubscriber) =
    state.Subscribers.TryRemove subscriber.Id |> ignore
    Interlocked.Decrement(&state.SubscriberCount) |> ignore
    subscriber.Done.TrySetResult() |> ignore

  let publishCrashAndFlush(state: AgentServerState, message: string) =
    log(state, AgentLogLevel.Error, $"[Mibo.Agent] Game crashed: {message}")

    Volatile.Write(&state.SseClosed, 1)

    let crash = Crash "The game stopped because of an unhandled error."

    let snapshot = [| for entry in state.Subscribers -> entry.Value |]

    for subscriber in snapshot do
      subscriber.Channel.Writer.TryWrite crash |> ignore
      subscriber.Channel.Writer.TryComplete() |> ignore

    let tasks: Task[] = [|
      for subscriber in snapshot -> subscriber.Done.Task :> Task
    |]

    if tasks.Length > 0 then
      try
        Task.WaitAll(tasks, 250) |> ignore
      with :? AggregateException ->
        ()

  let writeSseText
    (stream: NetworkStream, text: string, ct: CancellationToken)
    : Task<bool> = task {
    let bytes = Encoding.UTF8.GetBytes text
    use writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct)
    writeCts.CancelAfter(10_000)

    try
      do! stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
      do! stream.FlushAsync(writeCts.Token)
      return true
    with
    | :? OperationCanceledException -> return false
    | :? IOException -> return false
    | :? SocketException -> return false
    | :? ObjectDisposedException -> return false
  }

  let waitSse
    (reader: ChannelReader<AgentEvent>, ct: CancellationToken)
    : Task<SseWaitOutcome> = task {
    use timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct)

    try
      timeoutCts.CancelAfter(10_000)
      let! available = reader.WaitToReadAsync(timeoutCts.Token).AsTask()

      if available then
        return SseWaitOutcome.Available
      else
        return SseWaitOutcome.Closed
    with :? OperationCanceledException ->
      if ct.IsCancellationRequested then
        return SseWaitOutcome.Closed
      else
        return SseWaitOutcome.Heartbeat
  }

  let streamSse(args: SseStreamArgs) : Task = task {
    let state = args.State
    let stream = args.Stream
    let subscriber = args.Subscriber
    let ct = args.Token

    try
      let! connected = writeSseText(stream, ": connected\n\n", ct)

      if connected then
        let reader = subscriber.Channel.Reader
        let mutable running = true

        while running do
          let! outcome = waitSse(reader, ct)

          match outcome with
          | SseWaitOutcome.Available ->
            let mutable event = Unchecked.defaultof<AgentEvent>
            let mutable reading = true

            while reading && reader.TryRead(&event) do
              let! sent = writeSseText(stream, AgentEvents.format event, ct)

              if not sent then
                reading <- false
                running <- false
          | SseWaitOutcome.Heartbeat ->
            let! sent = writeSseText(stream, ": heartbeat\n\n", ct)

            if not sent then
              running <- false
          | SseWaitOutcome.Closed -> running <- false
    with
    | :? OperationCanceledException -> ()
    | :? IOException -> ()
    | :? SocketException -> ()
    | :? ObjectDisposedException -> ()
    | ex ->
      log(
        state,
        AgentLogLevel.Warning,
        $"[Mibo.Agent] Event stream failed: {ex.Message}"
      )
  }

  let connectionLogResponse(conn: ConnectionState, status: int) =
    let state = conn.Server

    if state.Options.Verbose && not conn.Logged then
      conn.Logged <- true

      let methodText =
        if String.IsNullOrEmpty conn.LogMethod then
          "-"
        else
          conn.LogMethod

      let pathText =
        if String.IsNullOrEmpty conn.LogPath then
          "-"
        else
          conn.LogPath

      log(
        state,
        AgentLogLevel.Debug,
        $"[Mibo.Agent] {methodText} {pathText} -> {status}"
      )

  let writeBytes
    (conn: ConnectionState, response: AgentHttp.HttpResponseSpec)
    : Task = task {
    if not(isNull conn.Stream) then
      let bytes = AgentHttp.buildResponse response
      conn.ResponseStarted <- true
      connectionLogResponse(conn, response.Status)

      use writeCts =
        CancellationTokenSource.CreateLinkedTokenSource(
          conn.Server.ShutdownCts.Token
        )

      writeCts.CancelAfter(10_000)

      try
        do! conn.Stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
        do! conn.Stream.FlushAsync(writeCts.Token)
      with
      | :? OperationCanceledException -> ()
      | :? IOException -> ()
      | :? SocketException -> ()
      | :? ObjectDisposedException -> ()
  }

  let inline sendJson
    (conn: ConnectionState, status: int, write: Utf8JsonWriter -> unit)
    : Task =
    writeBytes(
      conn,
      {
        Status = status
        ContentType = "application/json; charset=utf-8"
        Extra = []
        Body = AgentJson.bytes write
      }
    )

  let inline sendError
    (conn: ConnectionState, error: AgentHttp.HttpError)
    : Task =
    sendJson(
      conn,
      error.Status,
      AgentJson.writeErrorFields(error.Code, error.Message)
    )

  let inline sendErrorWith
    (
      conn: ConnectionState,
      error: AgentHttp.HttpError,
      extra: (string * string) list
    ) : Task =
    writeBytes(
      conn,
      {
        Status = error.Status
        ContentType = "application/json; charset=utf-8"
        Extra = extra
        Body = AgentJson.errorBytes(error.Code, error.Message)
      }
    )

  let inline sendText(conn: ConnectionState, status: int, text: string) : Task =
    writeBytes(
      conn,
      {
        Status = status
        ContentType = "text/plain; charset=utf-8"
        Extra = []
        Body = Encoding.UTF8.GetBytes text
      }
    )

  let sendContinue(conn: ConnectionState) : Task = task {
    if not(isNull conn.Stream) then
      let bytes = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n")

      use writeCts =
        CancellationTokenSource.CreateLinkedTokenSource(
          conn.Server.ShutdownCts.Token
        )

      writeCts.CancelAfter(10_000)

      try
        do! conn.Stream.WriteAsync(bytes, 0, bytes.Length, writeCts.Token)
        do! conn.Stream.FlushAsync(writeCts.Token)
      with
      | :? OperationCanceledException -> ()
      | :? IOException -> ()
      | :? SocketException -> ()
      | :? ObjectDisposedException -> ()
  }

  let inline sendRejection
    (conn: ConnectionState, rejection: HttpRejection)
    : Task =
    match rejection.ExtraHeaders with
    | [] -> sendError(conn, rejection.Error)
    | extra -> sendErrorWith(conn, rejection.Error, extra)

  let cleanupConnection(conn: ConnectionState) =
    if Interlocked.Exchange(&conn.Cleaned, 1) = 0 then
      if conn.Counted then
        Interlocked.Decrement(&conn.Server.ActiveConnections) |> ignore

      try
        conn.ReadCts.Dispose()
      with :? ObjectDisposedException ->
        ()

      try
        conn.Client.Client.Shutdown(SocketShutdown.Send)
      with
      | :? ObjectDisposedException
      | :? IOException
      | :? SocketException -> ()

      try
        conn.Client.Close()
      with
      | :? ObjectDisposedException
      | :? IOException
      | :? SocketException -> ()

  let isHostAllowed
    (state: AgentServerState, headers: Dictionary<string, string>)
    =
    let mutable host = ""

    if headers.TryGetValue("Host", &host) then
      host.Equals(
        $"127.0.0.1:{state.BoundPort}",
        StringComparison.OrdinalIgnoreCase
      )
      || host.Equals(
        $"localhost:{state.BoundPort}",
        StringComparison.OrdinalIgnoreCase
      )
    else
      false

  let isSessionAuthorized
    (state: AgentServerState, headers: Dictionary<string, string>)
    =
    let mutable authValue = ""

    let auth =
      if headers.TryGetValue("Authorization", &authValue) then
        Some authValue
      else
        None

    let mutable agentValue = ""

    let agentHeader =
      if headers.TryGetValue("X-Agent-Token", &agentValue) then
        Some agentValue
      else
        None

    let supplied =
      match auth, agentHeader with
      | Some value, None ->
        if value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) then
          Some(value.Substring("Bearer ".Length))
        else
          None
      | None, Some value -> if value.Length > 0 then Some value else None
      | _ -> None

    match supplied with
    | Some value ->
      let actualBytes = Encoding.UTF8.GetBytes value

      actualBytes.Length = state.TokenBytes.Length
      && CryptographicOperations.FixedTimeEquals(
        state.TokenBytes.AsSpan(),
        actualBytes.AsSpan()
      )
    | None -> false

  let isPublicRoute(request: AgentHttp.RequestHead) =
    request.Method = "GET" && request.Path = "/llms.txt"

  let rejection(error: AgentHttp.HttpError) : HttpRejection = {
    Error = error
    ExtraHeaders = []
  }

  let hostRejection
    (state: AgentServerState, request: AgentHttp.RequestHead)
    : HttpRejection option =
    if isHostAllowed(state, request.Headers) then
      None
    else
      Some(
        rejection(
          AgentHttp.error(403, "forbidden", "Invalid or missing Host header.")
        )
      )

  let originRejection(request: AgentHttp.RequestHead) : HttpRejection option =
    if request.Headers.ContainsKey "Origin" then
      Some(
        rejection(
          AgentHttp.error(403, "forbidden", "Origin header is not allowed.")
        )
      )
    else
      None

  let sessionRejection
    (state: AgentServerState, request: AgentHttp.RequestHead)
    : HttpRejection option =
    if isPublicRoute request || isSessionAuthorized(state, request.Headers) then
      None
    else
      Some(
        rejection(
          AgentHttp.error(
            401,
            "unauthorized",
            "Missing or invalid session token."
          )
        )
      )

  let shutdownRejection(state: AgentServerState) : HttpRejection option =
    if Volatile.Read(&state.ShuttingDown) <> 0 then
      Some(
        rejection(
          AgentHttp.error(
            503,
            "shutting_down",
            "The agent server is shutting down."
          )
        )
      )
    else
      None

  let framingRejection
    (request: AgentHttp.RequestHead, extra: byte[])
    : HttpRejection option =
    if extra.Length > 0 && request.ContentLength = 0 then
      Some(
        rejection(
          AgentHttp.error(
            400,
            "bad_request",
            "Pipelined requests are not supported."
          )
        )
      )
    elif request.Method = "GET" && request.ContentLength > 0 then
      Some(
        rejection(
          AgentHttp.error(
            400,
            "bad_request",
            "GET requests must not have a request body."
          )
        )
      )
    else
      None

  let methodRejection(request: AgentHttp.RequestHead) : HttpRejection option =
    if
      request.Method = "CONNECT"
      || (request.Method <> "GET"
          && request.Method <> "POST"
          && request.Method <> "DELETE")
    then
      Some {
        Error =
          AgentHttp.error(405, "method_not_allowed", "Method not allowed.")
        ExtraHeaders = [ "Allow", "GET, POST, DELETE" ]
      }
    else
      None

  let validateRequestHead
    (state: AgentServerState, request: AgentHttp.RequestHead, extra: byte[])
    : HttpRejection option =
    hostRejection(state, request)
    |> Option.orElseWith(fun () -> originRejection request)
    |> Option.orElseWith(fun () -> sessionRejection(state, request))
    |> Option.orElseWith(fun () -> shutdownRejection state)
    |> Option.orElseWith(fun () -> framingRejection(request, extra))
    |> Option.orElseWith(fun () -> methodRejection request)

  let allowedMethods(path: string) : string[] voption =
    match path with
    | "/llms.txt"
    | "/stats"
    | "/state"
    | "/screenshot"
    | "/events" -> ValueSome [| "GET" |]
    | "/input"
    | "/pause"
    | "/resume"
    | "/step"
    | "/quit" -> ValueSome [| "POST" |]
    | "/driver" -> ValueSome [| "POST"; "DELETE" |]
    | _ -> ValueNone

  let driverTokenFromHeaders(headers: Dictionary<string, string>) =
    let mutable value = ""

    if headers.TryGetValue("X-Driver-Token", &value) && value.Length > 0 then
      Some value
    else
      None

  let isJsonContentType(headers: Dictionary<string, string>) =
    let mutable value = ""

    if not(headers.TryGetValue("Content-Type", &value)) then
      false
    else
      let separator = value.IndexOf ';'

      let mediaType =
        (if separator >= 0 then
           value.Substring(0, separator)
         else
           value)
          .Trim()

      mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)

  let readRequestBody
    (ctx: RequestContext)
    : Task<Result<byte[], AgentHttp.HttpError>> = task {
    let conn = ctx.Connection
    let request = ctx.Request

    if request.ExpectContinue then
      do! sendContinue conn

    conn.ReadCts.CancelAfter(10_000)

    let! result =
      AgentHttp.readBody {
        Stream = conn.Stream
        Client = conn.Client
        Extra = ctx.Extra
        Length = request.ContentLength
        Token = conn.ReadCts.Token
        IsShuttingDown = fun () -> Volatile.Read(&conn.Server.ShuttingDown) <> 0
      }

    conn.ReadCts.CancelAfter(Timeout.Infinite)
    return result
  }

  let reserveScreenshotWaiter(state: AgentServerState) : bool =
    let mutable reserved = false
    let mutable retry = true

    while retry do
      let current = Volatile.Read(&state.ActiveShotWaiters)

      if current >= 64 then
        retry <- false
      elif
        Interlocked.CompareExchange(
          &state.ActiveShotWaiters,
          current + 1,
          current
        )
          =
          current
      then
        reserved <- true
        retry <- false

    reserved

  let requestScreenshot
    (state: AgentServerState, screenshot: ScreenshotRequest)
    : ScreenshotWaiter option =
    if reserveScreenshotWaiter state then
      let id = nextId state

      let waiter = new ScreenshotWaiter(id, screenshot.Path, screenshot.IsAsync)

      state.ShotWaiters.Enqueue waiter
      Some waiter
    else
      None

  let getOrCreatePendingState
    (state: AgentServerState)
    : TaskCompletionSource<StateReply> =
    lock state.PendingStateLock (fun () ->
      let pending =
        match state.PendingState with
        | ValueSome existing -> existing
        | ValueNone ->
          let created =
            TaskCompletionSource<StateReply>(
              TaskCreationOptions.RunContinuationsAsynchronously
            )

          state.PendingState <- ValueSome created
          created

      state.PendingStateWaiters <- state.PendingStateWaiters + 1
      pending)

  let parseScreenshotQuery
    (state: AgentServerState, query: Dictionary<string, string>)
    : Result<ScreenshotRequest, AgentHttp.HttpError> =
    let pathResult =
      match AgentQuery.tryGet(query, "path") with
      | None -> Ok ValueNone
      | Some raw ->
        AgentPaths.validate(state.ScreenshotRoot, raw)
        |> Result.map ValueSome
        |> Result.mapError(fun error ->
          AgentHttp.error(
            400,
            "invalid_path",
            ScreenshotPathError.message error
          ))

    match pathResult with
    | Error error -> Error error
    | Ok path ->
      match AgentQuery.parseBool(query, "async") with
      | Error error ->
        Error(
          AgentHttp.error(400, "invalid_query", AgentQueryError.message error)
        )
      | Ok isAsync ->
        if isAsync && path.IsNone then
          Error(
            AgentHttp.error(
              400,
              "invalid_query",
              "The async parameter requires the path parameter."
            )
          )
        else
          Ok { Path = path; IsAsync = isAsync }

  let tryStartStep
    (state: AgentServerState, query: StepQuery)
    : Result<StepRequest, AgentHttp.HttpError> =
    if Interlocked.CompareExchange(&state.StepInFlight, 1, 0) <> 0 then
      Error(
        AgentHttp.error(
          409,
          "step_in_progress",
          "A step request is already in progress."
        )
      )
    else
      let id = nextId state

      let request = new StepRequest(id, query.Frames, query.Dt, query.IsAsync)

      Interlocked.Exchange(&state.ActiveStep, request) |> ignore

      if enqueueControl(state, AgentControlMsg.Step request) then
        Ok request
      else
        if request.TryComplete() then
          Interlocked.Exchange(&state.StepInFlight, 0) |> ignore

          Interlocked.CompareExchange(
            &state.ActiveStep,
            Unchecked.defaultof<StepRequest>,
            request
          )
          |> ignore

        Error(AgentHttp.error(429, "queue_full", "The control queue is full."))

  let writeSseHeaders(conn: ConnectionState) : Task<bool> = task {
    if isNull conn.Stream then
      return false
    else
      let headers =
        "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n"

      let headerBytes = Encoding.ASCII.GetBytes headers

      use headerCts =
        CancellationTokenSource.CreateLinkedTokenSource(
          conn.Server.ShutdownCts.Token
        )

      headerCts.CancelAfter(10_000)

      try
        do!
          conn.Stream.WriteAsync(
            headerBytes,
            0,
            headerBytes.Length,
            headerCts.Token
          )

        do! conn.Stream.FlushAsync(headerCts.Token)
        return true
      with
      | :? OperationCanceledException -> return false
      | :? IOException -> return false
      | :? SocketException -> return false
      | :? ObjectDisposedException -> return false
  }

  let handleLlmsTxt(ctx: RequestContext) : Task =
    sendText(ctx.Connection, 200, AgentDiscovery.llmsText)

  let readStats(state: AgentServerState) : AgentStatsSnapshot =
    let frame = Volatile.Read(&state.StatFrame)

    let totalTimeMs =
      float(Volatile.Read(&state.StatTotalTicks))
      / float TimeSpan.TicksPerMillisecond

    let paused = Volatile.Read(&state.StatPaused) <> 0
    let width = Volatile.Read(&state.StatWidth)
    let height = Volatile.Read(&state.StatHeight)
    let inFlight = Volatile.Read(&state.StepInFlight) <> 0
    let profilerBox = Volatile.Read(&state.LatestProfilerBox)

    let profiler =
      if isNull profilerBox then
        ValueNone
      else
        ValueSome(profilerBox :?> FrameStats)

    {
      Frame = frame
      TotalTimeMs = totalTimeMs
      Paused = paused
      Width = width
      Height = height
      StepInFlight = inFlight
      Profiler = profiler
    }

  let handleStats(ctx: RequestContext) : Task =
    let stats = readStats ctx.Connection.Server

    sendJson(ctx.Connection, 200, AgentJson.writeStats stats)

  let awaitReply
    (reply: Task<'T>, timeout: TimeSpan, ct: CancellationToken)
    : Task<'T voption> = task {
    try
      let! value = reply.WaitAsync(timeout, ct)
      return ValueSome value
    with
    | :? TimeoutException -> return ValueNone
    | :? OperationCanceledException -> return ValueNone
  }

  let stateFailureError(failure: AgentFailure) =
    match failure with
    | AgentFailure.ShuttingDown
    | AgentFailure.GameExited ->
      AgentHttp.error(
        503,
        "shutting_down",
        "The game stopped before the state request completed."
      )
    | AgentFailure.StepInProgress
    | AgentFailure.StepFailed _
    | AgentFailure.ScreenshotFailed _
    | AgentFailure.StateFailed _ ->
      AgentHttp.error(500, "state_failed", AgentFailure.message failure)

  let handleSyncState
    (conn: ConnectionState, pending: TaskCompletionSource<StateReply>)
    : Task = task {
    let state = conn.Server

    match!
      awaitReply(
        pending.Task,
        TimeSpan.FromSeconds 60.0,
        state.ShutdownCts.Token
      )
    with
    | ValueNone ->
      releasePendingStateWaiter(state, pending)

      if not state.ShutdownCts.IsCancellationRequested then
        do!
          sendError(
            conn,
            AgentHttp.error(
              503,
              "request_timeout",
              "The state request timed out."
            )
          )
    | ValueSome(StateError failure) ->
      do! sendError(conn, stateFailureError failure)
    | ValueSome(StateOk snapshot) ->
      do!
        writeBytes(
          conn,
          {
            Status = 200
            ContentType = "text/plain; charset=utf-8"
            Extra = List.singleton("X-Mibo-Frame", string snapshot.Frame)
            Body = snapshot.Bytes
          }
        )
  }

  let handleState(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif not state.HasState then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "state_disabled",
            "State serialization is disabled. Register a serializer with withAgentState."
          )
        )
    else
      let pending = getOrCreatePendingState state
      do! handleSyncState(conn, pending)
  }

  let screenshotFailureError(failure: AgentFailure) =
    match failure with
    | AgentFailure.ShuttingDown
    | AgentFailure.GameExited ->
      AgentHttp.error(
        503,
        "shutting_down",
        "The game stopped before the screenshot completed."
      )
    | _ ->
      AgentHttp.error(500, "screenshot_failed", AgentFailure.message failure)

  let screenshotPngResponse
    (image: ScreenshotFile)
    : AgentHttp.HttpResponseSpec = {
    Status = 200
    ContentType = "image/png"
    Extra = [
      "X-Mibo-Frame", string image.Frame
      "X-Mibo-Width", string image.Width
      "X-Mibo-Height", string image.Height
    ]
    Body = image.Png
  }

  let handleSyncScreenshot
    (conn: ConnectionState, waiter: ScreenshotWaiter)
    : Task = task {
    let state = conn.Server

    let! replyOption =
      awaitReply(
        waiter.Completion.Task,
        TimeSpan.FromSeconds 60.0,
        state.ShutdownCts.Token
      )

    match replyOption with
    | ValueNone ->
      if waiter.TryComplete() then
        Interlocked.Decrement(&state.ActiveShotWaiters) |> ignore

      if not state.ShutdownCts.IsCancellationRequested then
        do!
          sendError(
            conn,
            AgentHttp.error(
              503,
              "request_timeout",
              "The screenshot request timed out."
            )
          )
    | ValueSome(ScreenshotError failure) ->
      do! sendError(conn, screenshotFailureError failure)
    | ValueSome(ScreenshotOk image) ->
      match image.Path with
      | ValueSome fullPath ->
        do!
          sendJson(
            conn,
            200,
            AgentJson.writeScreenshotResult {
              Id = waiter.Id
              Path = fullPath
              Frame = image.Frame
              Width = image.Width
              Height = image.Height
            }
          )
      | ValueNone -> do! writeBytes(conn, screenshotPngResponse image)
  }

  let handleScreenshot(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    else
      match parseScreenshotQuery(state, ctx.Query) with
      | Error error -> do! sendError(conn, error)
      | Ok screenshot ->
        match requestScreenshot(state, screenshot) with
        | None ->
          do!
            sendError(
              conn,
              AgentHttp.error(
                429,
                "queue_full",
                "Too many pending screenshot requests."
              )
            )
        | Some waiter ->
          if screenshot.IsAsync then
            do! sendJson(conn, 202, AgentJson.writeAccepted waiter.Id)
          else
            do! handleSyncScreenshot(conn, waiter)
  }

  let handleEvents(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    else
      match tryRegisterSse state with
      | None ->
        if
          Volatile.Read(&state.SseClosed) <> 0
          || Volatile.Read(&state.ShuttingDown) <> 0
        then
          do!
            sendError(
              conn,
              AgentHttp.error(
                503,
                "shutting_down",
                "Event streaming is closing."
              )
            )
        else
          do!
            sendError(
              conn,
              AgentHttp.error(
                429,
                "subscriber_limit",
                "Too many event stream subscribers."
              )
            )
      | Some subscriber ->
        try
          conn.ResponseStarted <- true
          connectionLogResponse(conn, 200)
          let! headersSent = writeSseHeaders conn

          if headersSent then
            do!
              streamSse {
                State = state
                Stream = conn.Stream
                Subscriber = subscriber
                Token = state.ShutdownCts.Token
              }
        finally
          unregisterSse(state, subscriber)
  }

  let dispatchInput(ctx: RequestContext, operations: InputOverlayOp[]) : Task =
    task {
      let conn = ctx.Connection
      let state = conn.Server

      match state.Overlay with
      | ValueSome overlay ->
        if overlay.TryEnqueue operations then
          refreshWriteLease(state, ctx.DriverToken)
          do! sendJson(conn, 202, AgentJson.writeOkFields)
        else
          do!
            sendError(
              conn,
              AgentHttp.error(429, "queue_full", "The input queue is full.")
            )
      | ValueNone ->
        do!
          sendError(
            conn,
            AgentHttp.error(
              409,
              "input_disabled",
              "Input is disabled. The game was not started with input."
            )
          )
    }

  let handleInputBody(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let! bodyResult = readRequestBody ctx

    match bodyResult with
    | Error error -> do! sendError(conn, error)
    | Ok body ->
      match AgentInput.parse body with
      | Error inputError ->
        do!
          sendError(
            conn,
            AgentHttp.error(
              400,
              "invalid_input",
              AgentInputError.message inputError
            )
          )
      | Ok operations -> do! dispatchInput(ctx, operations)
  }

  let handleInput(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif not(checkWriteAccess(state, ctx.DriverToken)) then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "driver_locked",
            "A driver lease is held. Send the X-Driver-Token header."
          )
        )
    elif state.Overlay.IsNone then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "input_disabled",
            "Input is disabled. The game was not started with input."
          )
        )
    elif not ctx.IsJsonContentType then
      do!
        sendError(
          conn,
          AgentHttp.error(
            415,
            "unsupported_media_type",
            "Content-Type must be application/json."
          )
        )
    elif ctx.Request.ContentLength = 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(400, "invalid_input", "The request body is required.")
        )
    else
      do! handleInputBody ctx
  }

  let handlePauseResume(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif not(checkWriteAccess(state, ctx.DriverToken)) then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "driver_locked",
            "A driver lease is held. Send the X-Driver-Token header."
          )
        )
    elif ctx.Request.ContentLength > 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(
            400,
            "bad_request",
            "This route does not accept a request body."
          )
        )
    else
      let message =
        if ctx.Request.Path = "/pause" then
          AgentControlMsg.Pause
        else
          AgentControlMsg.Resume

      if enqueueControl(state, message) then
        refreshWriteLease(state, ctx.DriverToken)
        do! sendJson(conn, 202, AgentJson.writeOkFields)
      else
        do!
          sendError(
            conn,
            AgentHttp.error(429, "queue_full", "The control queue is full.")
          )
  }

  let stepFailureError(failure: AgentFailure) =
    match failure with
    | AgentFailure.ShuttingDown
    | AgentFailure.GameExited ->
      AgentHttp.error(
        503,
        "shutting_down",
        "The game stopped before the step completed."
      )
    | AgentFailure.StepInProgress ->
      AgentHttp.error(
        409,
        "step_in_progress",
        "A step request is already in progress."
      )
    | _ -> AgentHttp.error(500, "step_failed", AgentFailure.message failure)

  let handleSyncStep(conn: ConnectionState, request: StepRequest) : Task = task {
    let state = conn.Server

    let! replyOption =
      awaitReply(
        request.Completion.Task,
        TimeSpan.FromSeconds 120.0,
        state.ShutdownCts.Token
      )

    match replyOption with
    | ValueNone ->
      if request.TryComplete() then
        Interlocked.Exchange(&state.StepInFlight, 0) |> ignore

        Interlocked.CompareExchange(
          &state.ActiveStep,
          Unchecked.defaultof<StepRequest>,
          request
        )
        |> ignore

      if not state.ShutdownCts.IsCancellationRequested then
        do!
          sendError(
            conn,
            AgentHttp.error(
              503,
              "request_timeout",
              "The step request timed out."
            )
          )
    | ValueSome(StepError failure) ->
      do! sendError(conn, stepFailureError failure)
    | ValueSome(StepOk result) ->
      do! sendJson(conn, 200, AgentJson.writeStepResult(request.Id, result))
  }

  let handleStep(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif not(checkWriteAccess(state, ctx.DriverToken)) then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "driver_locked",
            "A driver lease is held. Send the X-Driver-Token header."
          )
        )
    elif ctx.Request.ContentLength > 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(
            400,
            "bad_request",
            "The step route accepts query parameters only."
          )
        )
    else
      match AgentQuery.parseStepQuery ctx.Query with
      | Error error ->
        do!
          sendError(
            conn,
            AgentHttp.error(400, "invalid_query", AgentQueryError.message error)
          )
      | Ok stepQuery ->
        match tryStartStep(state, stepQuery) with
        | Error error -> do! sendError(conn, error)
        | Ok request ->
          refreshWriteLease(state, ctx.DriverToken)

          if stepQuery.IsAsync then
            do! sendJson(conn, 202, AgentJson.writeAccepted request.Id)
          else
            do! handleSyncStep(conn, request)
  }

  let handleQuit(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if not(checkWriteAccess(state, ctx.DriverToken)) then
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "driver_locked",
            "A driver lease is held. Send the X-Driver-Token header."
          )
        )
    elif ctx.Request.ContentLength > 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(
            400,
            "bad_request",
            "This route does not accept a request body."
          )
        )
    else
      Volatile.Write(&state.QuitRequested, 1)
      refreshWriteLease(state, ctx.DriverToken)
      do! sendJson(conn, 202, AgentJson.writeOkFields)
  }

  let handleClaimDriver(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif ctx.Request.ContentLength > 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(
            400,
            "bad_request",
            "This route does not accept a request body."
          )
        )
    else
      match claimDriver(state, ctx.DriverToken) with
      | Some claimed ->
        do!
          sendJson(conn, 200, AgentJson.writeDriver(claimed, state.TtlSeconds))
      | None ->
        do!
          sendError(
            conn,
            AgentHttp.error(
              409,
              "driver_locked",
              "A driver lease is held. Send the X-Driver-Token header."
            )
          )
  }

  let handleReleaseDriver(ctx: RequestContext) : Task = task {
    let conn = ctx.Connection
    let state = conn.Server

    if Volatile.Read(&state.QuitRequested) <> 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(503, "shutting_down", "The game is quitting.")
        )
    elif ctx.Request.ContentLength > 0 then
      do!
        sendError(
          conn,
          AgentHttp.error(
            400,
            "bad_request",
            "This route does not accept a request body."
          )
        )
    elif releaseDriver(state, ctx.DriverToken) then
      do! sendJson(conn, 200, AgentJson.writeOkFields)
    else
      do!
        sendError(
          conn,
          AgentHttp.error(
            409,
            "driver_locked",
            "A driver lease is held. Send the X-Driver-Token header."
          )
        )
  }

  let dispatchRequest(ctx: RequestContext) : Task =
    match ctx.Request.Method, ctx.Request.Path with
    | "GET", "/llms.txt" -> handleLlmsTxt ctx
    | "GET", "/stats" -> handleStats ctx
    | "GET", "/state" -> handleState ctx
    | "GET", "/screenshot" -> handleScreenshot ctx
    | "GET", "/events" -> handleEvents ctx
    | "POST", "/input" -> handleInput ctx
    | "POST", "/pause"
    | "POST", "/resume" -> handlePauseResume ctx
    | "POST", "/step" -> handleStep ctx
    | "POST", "/quit" -> handleQuit ctx
    | "POST", "/driver" -> handleClaimDriver ctx
    | "DELETE", "/driver" -> handleReleaseDriver ctx
    | _ ->
      sendError(
        ctx.Connection,
        AgentHttp.error(404, "not_found", "Route not found.")
      )

  let dispatchQuery
    (
      conn: ConnectionState,
      request: AgentHttp.RequestHead,
      block: AgentHttp.HeaderBlock
    ) : Task = task {
    match AgentQuery.parse request.Query with
    | Error error ->
      do!
        sendError(
          conn,
          AgentHttp.error(400, "invalid_query", AgentQueryError.message error)
        )
    | Ok query ->
      let ctx: RequestContext = {
        Connection = conn
        Request = request
        Query = query
        DriverToken = driverTokenFromHeaders request.Headers
        IsJsonContentType = isJsonContentType request.Headers
        Extra = block.Extra
      }

      do! dispatchRequest ctx
  }

  let handleParsedHead
    (
      conn: ConnectionState,
      request: AgentHttp.RequestHead,
      block: AgentHttp.HeaderBlock
    ) : Task = task {
    let state = conn.Server

    match validateRequestHead(state, request, block.Extra) with
    | Some rejection -> do! sendRejection(conn, rejection)
    | None ->
      match allowedMethods request.Path with
      | ValueNone ->
        do!
          sendError(conn, AgentHttp.error(404, "not_found", "Route not found."))
      | ValueSome methods ->
        if not(Array.contains request.Method methods) then
          do!
            sendErrorWith(
              conn,
              AgentHttp.error(
                405,
                "method_not_allowed",
                "Method not allowed for this route."
              ),
              [ "Allow", String.concat ", " methods ]
            )
        else
          do! dispatchQuery(conn, request, block)
  }

  let createConnection
    (
      state: AgentServerState,
      client: TcpClient,
      readCts: CancellationTokenSource
    ) : ConnectionState = {
    Client = client
    Stream = null
    Server = state
    ReadCts = readCts
    LogMethod = ""
    LogPath = ""
    ResponseStarted = false
    Logged = false
    Counted = false
    Cleaned = 0
  }

  let headerReadError
    (error: AgentHttp.HeaderReadError)
    : AgentHttp.HttpError option =
    match error with
    | AgentHttp.HeaderReadError.NoRequest
    | AgentHttp.HeaderReadError.Canceled -> None
    | AgentHttp.HeaderReadError.TooLarge ->
      Some(
        AgentHttp.error(
          413,
          "headers_too_large",
          "Request headers exceed 8192 bytes."
        )
      )
    | AgentHttp.HeaderReadError.TimedOut ->
      Some(
        AgentHttp.error(
          408,
          "request_timeout",
          "Timed out while reading request headers."
        )
      )
    | AgentHttp.HeaderReadError.Incomplete ->
      Some(
        AgentHttp.error(
          400,
          "bad_request",
          "The request ended before the headers were complete."
        )
      )
    | AgentHttp.HeaderReadError.Malformed ->
      Some(
        AgentHttp.error(400, "bad_request", "Bare line feed is not allowed.")
      )

  let sendInternalError(conn: ConnectionState) : Task = task {
    try
      do!
        writeBytes(
          conn,
          {
            Status = 500
            ContentType = "application/json; charset=utf-8"
            Extra = []
            Body =
              AgentJson.errorBytes("internal_error", "Internal server error.")
          }
        )
    with
    | :? OperationCanceledException
    | :? IOException
    | :? SocketException
    | :? ObjectDisposedException -> ()
  }

  let handleHeadResult
    (conn: ConnectionState)
    (headResult: Result<AgentHttp.HeaderBlock, AgentHttp.HeaderReadError>)
    : Task = task {
    match headResult with
    | Error readError ->
      match headerReadError readError with
      | Some httpError -> do! sendError(conn, httpError)
      | None -> ()
    | Ok block ->
      match AgentHttp.parseHead block.Bytes with
      | Error err -> do! sendError(conn, err)
      | Ok request ->
        conn.LogMethod <- request.Method
        conn.LogPath <- request.Path
        do! handleParsedHead(conn, request, block)
  }

  let handleConnection(state: AgentServerState, client: TcpClient) : Task = task {
    let readCts =
      CancellationTokenSource.CreateLinkedTokenSource(state.ShutdownCts.Token)

    let conn = createConnection(state, client, readCts)

    try
      try
        conn.Stream <- client.GetStream()
        client.NoDelay <- true
        let active = Interlocked.Increment(&state.ActiveConnections)
        conn.Counted <- true

        if active > 64 then
          do!
            sendError(
              conn,
              AgentHttp.error(
                503,
                "server_busy",
                "Too many active connections."
              )
            )
        elif Volatile.Read(&state.ShuttingDown) <> 0 then
          do!
            sendError(
              conn,
              AgentHttp.error(
                503,
                "shutting_down",
                "The agent server is shutting down."
              )
            )
        else
          readCts.CancelAfter(10_000)

          let! headResult =
            AgentHttp.readHeaderBlock(
              conn.Stream,
              readCts.Token,
              fun () -> Volatile.Read(&state.ShuttingDown) <> 0
            )

          readCts.CancelAfter(Timeout.Infinite)
          do! handleHeadResult conn headResult
      with
      | :? OperationCanceledException -> ()
      | :? IOException -> ()
      | :? SocketException -> ()
      | :? ObjectDisposedException -> ()
      | ex ->
        log(
          state,
          AgentLogLevel.Warning,
          $"[Mibo.Agent] Request failed: {ex.Message}"
        )

        if not conn.ResponseStarted && not(isNull conn.Stream) then
          do! sendInternalError conn
    finally
      cleanupConnection conn
  }

  let acceptLoop(state: AgentServerState) : Task = task {
    let mutable running = true

    while running do
      try
        let! client =
          state.Listener.AcceptTcpClientAsync(state.ShutdownCts.Token).AsTask()

        let id = Interlocked.Increment(&state.NextConnectionId)

        if state.ShutdownCts.IsCancellationRequested then
          client.Close()
        else
          let handler =
            Async.StartAsTask(
              async {
                try
                  do! handleConnection(state, client) |> Async.AwaitTask
                finally
                  client.Close()
              },
              cancellationToken = state.ShutdownCts.Token
            )

          state.Connections[id] <- handler

          handler.ContinueWith(
            (fun (_: Task) -> state.Connections.TryRemove id |> ignore),
            TaskScheduler.Default
          )
          |> ignore
      with
      | :? OperationCanceledException -> running <- false
      | :? ObjectDisposedException -> running <- false
      | :? SocketException -> running <- false
      | ex ->
        if Volatile.Read(&state.ShuttingDown) = 0 then
          log(
            state,
            AgentLogLevel.Warning,
            $"[Mibo.Agent] Accept failed: {ex.Message}"
          )
        else
          running <- false

    return ()
  }

  let startListening(state: AgentServerState) =
    if
      Interlocked.Exchange(&state.Started, 1) = 0
      && Volatile.Read(&state.Disposed) = 0
    then
      log(
        state,
        AgentLogLevel.Info,
        $"[Mibo.Agent] Listening on {state.BaseUrl} token={state.Token} (docs: /llms.txt)"
      )

      acceptLoop state |> ignore

  let updateStats(state: AgentServerState, stats: AgentFrameStats) =
    Volatile.Write(&state.StatFrame, stats.Frame)

    Volatile.Write(&state.StatTotalTicks, stats.TotalTime.Ticks)

    Volatile.Write(&state.StatPaused, if stats.Paused then 1 else 0)

    Volatile.Write(&state.StatWidth, stats.Width)
    Volatile.Write(&state.StatHeight, stats.Height)

    let changed =
      match state.LatestProfilerValue, stats.Profiler with
      | ValueNone, ValueNone -> false
      | ValueSome previous, ValueSome current ->
        not(FrameStatsCompare.equal(previous, current))
      | _ -> true

    if changed then
      state.LatestProfilerValue <- stats.Profiler

      match stats.Profiler with
      | ValueSome profiler ->
        Volatile.Write(&state.LatestProfilerBox, box profiler)
      | ValueNone -> Volatile.Write(&state.LatestProfilerBox, (null: obj))

  let tryDequeueControl(state: AgentServerState) : AgentControlMsg voption =
    let mutable message = Unchecked.defaultof<AgentControlMsg>

    if state.ControlQueue.TryDequeue(&message) then
      Interlocked.Decrement(&state.PendingControl) |> ignore
      ValueSome message
    else
      ValueNone

  let drainScreenshotWaiters
    (state: AgentServerState, batch: ResizeArray<ScreenshotWaiter>)
    =
    let mutable count = 0

    if not(isNull batch) then
      let mutable waiter = Unchecked.defaultof<ScreenshotWaiter>

      while state.ShotWaiters.TryDequeue(&waiter) do
        if not(isNull waiter) && not waiter.IsCompleted then
          batch.Add waiter
          count <- count + 1

    count

  let hasPendingState(state: AgentServerState) =
    lock state.PendingStateLock (fun () -> state.PendingState.IsSome)

  let pendingStateWaiterCount(state: AgentServerState) =
    lock state.PendingStateLock (fun () -> state.PendingStateWaiters)

  let pendingScreenshotCount(state: AgentServerState) = state.ShotWaiters.Count

  let failPendingWork(state: AgentServerState) =
    let pendingShots = ResizeArray<ScreenshotWaiter>()
    let mutable waiter = Unchecked.defaultof<ScreenshotWaiter>

    while state.ShotWaiters.TryDequeue(&waiter) do
      if not(isNull waiter) then
        pendingShots.Add waiter

    failScreenshots(state, pendingShots, "shutting_down")
    failState(state, "shutting_down")
    let active = Volatile.Read(&state.ActiveStep)

    if not(isNull active) then
      failStep(state, active, "shutting_down")

    let mutable message = Unchecked.defaultof<AgentControlMsg>

    while state.ControlQueue.TryDequeue(&message) do
      match message with
      | AgentControlMsg.Step request ->
        failStep(state, request, "shutting_down")
      | _ -> ()

    Interlocked.Exchange(&state.PendingControl, 0) |> ignore

  let waitForConnections(state: AgentServerState) =
    try
      let tasks = state.Connections.Values |> Seq.toArray

      if tasks.Length > 0 then
        Task.WaitAll(tasks, 500) |> ignore
    with :? AggregateException ->
      ()

  let dispose(state: AgentServerState) =
    if Interlocked.Exchange(&state.Disposed, 1) = 0 then
      Volatile.Write(&state.ShuttingDown, 1)
      Volatile.Write(&state.SseClosed, 1)

      try
        state.Listener.Stop()
      with
      | :? SocketException
      | :? ObjectDisposedException -> ()

      try
        state.ShutdownCts.Cancel()
      with
      | :? AggregateException
      | :? ObjectDisposedException -> ()

      for entry in state.Subscribers do
        entry.Value.Channel.Writer.TryComplete() |> ignore

      failPendingWork state
      waitForConnections state

      for entry in state.Subscribers do
        entry.Value.Done.TrySetResult() |> ignore

      try
        state.ShutdownCts.Dispose()
      with :? ObjectDisposedException ->
        ()

      log(state, AgentLogLevel.Info, "[Mibo.Agent] Stopped")

  let bindPort(port: int) =
    let candidate = new TcpListener(IPAddress.Loopback, port)

    try
      candidate.Start()
      candidate
    with :? SocketException ->
      try
        candidate.Stop()
      with
      | :? SocketException
      | :? ObjectDisposedException -> ()

      reraise()

  let bindListener(options: AgentOptions) =
    match options.Port with
    | ValueSome 0 -> bindPort 0
    | ValueSome port -> bindPort port
    | ValueNone ->
      try
        bindPort 17420
      with :? SocketException as ex ->
        if ex.SocketErrorCode = SocketError.AddressAlreadyInUse then
          bindPort 0
        else
          reraise()

  let resolveScreenshotRoot(options: AgentOptions) =
    let resolved =
      match options.ScreenshotRoot with
      | ValueSome root -> root
      | ValueNone ->
        Path.Combine(
          Path.GetTempPath(),
          "mibo-agent",
          string Environment.ProcessId
        )

    Path.TrimEndingDirectorySeparator(Path.GetFullPath resolved)

  let createState(args: AgentServerArgs) : AgentServerState =
    let options = args.Options
    let overlay = args.Overlay

    match AgentOptions.validate options with
    | Error errors ->
      invalidArg
        "options"
        (errors |> List.map AgentOptions.errorMessage |> String.concat " ")
    | Ok() -> ()

    let listener = bindListener options

    let boundPort =
      match listener.LocalEndpoint with
      | :? IPEndPoint as endpoint -> endpoint.Port
      | _ -> 0

    let token = RandomNumberGenerator.GetHexString(32)
    let tokenBytes = Encoding.UTF8.GetBytes token
    let baseUrl = $"http://127.0.0.1:{boundPort}"

    let screenshotRoot = resolveScreenshotRoot options

    let ttlSeconds = options.DriverLeaseSeconds
    let ttlTicks = int64(float ttlSeconds * float Stopwatch.Frequency)

    {
      Options = options
      Overlay = overlay
      HasState = args.HasState
      Listener = listener
      BoundPort = boundPort
      Token = token
      TokenBytes = tokenBytes
      BaseUrl = baseUrl
      ScreenshotRoot = screenshotRoot
      TtlSeconds = ttlSeconds
      TtlTicks = ttlTicks
      DriverLease = Unchecked.defaultof<DriverLease>
      ControlQueue = ConcurrentQueue<AgentControlMsg>()
      ShotWaiters = ConcurrentQueue<ScreenshotWaiter>()
      PendingStateLock = obj()
      PendingState = ValueNone
      PendingStateWaiters = 0
      PendingControl = 0
      ActiveShotWaiters = 0
      StepInFlight = 0
      ActiveStep = Unchecked.defaultof<StepRequest>
      NextRequestId = 0L
      NextSubscriberId = 0
      NextConnectionId = 0
      QuitRequested = 0
      ShuttingDown = 0
      SseClosed = 0
      Disposed = 0
      Started = 0
      ActiveConnections = 0
      StatFrame = 0L
      StatTotalTicks = 0L
      StatPaused = 0
      StatWidth = 0
      StatHeight = 0
      LatestProfilerBox = null
      LatestProfilerValue = ValueNone
      Subscribers = ConcurrentDictionary<int, SseSubscriber>()
      SubscriberCount = 0
      Connections = ConcurrentDictionary<int, Task>()
      ShutdownCts = new CancellationTokenSource()
    }

  let create(args: AgentServerArgs) : IAgentServer =
    let state = createState args

    {
      new IAgentServer with
        member _.Port = state.BoundPort
        member _.Token = state.Token
        member _.BaseUrl = state.BaseUrl
        member _.ScreenshotRoot = state.ScreenshotRoot

        member _.QuitRequested = Volatile.Read(&state.QuitRequested) <> 0

        member _.StartListening() = startListening state
        member _.UpdateStats stats = updateStats(state, stats)
        member _.TryDequeueControl() = tryDequeueControl state

        member _.DrainScreenshotWaiters batch =
          drainScreenshotWaiters(state, batch)

        member _.CompleteScreenshots batch = completeScreenshots(state, batch)

        member _.FailScreenshots(batch, message) =
          failScreenshots(state, batch, message)

        member _.HasPendingState = hasPendingState state

        member _.PendingStateWaiterCount = pendingStateWaiterCount state

        member _.PendingScreenshotCount = pendingScreenshotCount state

        member _.CompleteState(body, frame) = completeState(state, body, frame)

        member _.FailState message = failState(state, message)

        member _.CompleteStep completion = completeStep(state, completion)

        member _.FailStep(request, message) = failStep(state, request, message)

        member _.PublishCrashAndFlush message =
          publishCrashAndFlush(state, message)

        member _.Dispose() = dispose state
    }

type internal AgentServer(args: AgentServerArgs) =
  let service = AgentServer.create args

  member _.Port = service.Port
  member _.Token = service.Token
  member _.BaseUrl = service.BaseUrl
  member _.ScreenshotRoot = service.ScreenshotRoot
  member _.QuitRequested = service.QuitRequested
  member _.StartListening() = service.StartListening()

  member _.UpdateStats(stats: AgentFrameStats) = service.UpdateStats stats

  member _.TryDequeueControl() = service.TryDequeueControl()

  member _.DrainScreenshotWaiters(batch: ResizeArray<ScreenshotWaiter>) =
    service.DrainScreenshotWaiters batch

  member _.CompleteScreenshots(batch: AgentScreenshotBatch) =
    service.CompleteScreenshots batch

  member _.FailScreenshots
    (batch: ResizeArray<ScreenshotWaiter>, message: string)
    =
    service.FailScreenshots(batch, message)

  member _.HasPendingState = service.HasPendingState

  member _.PendingStateWaiterCount = service.PendingStateWaiterCount

  member _.PendingScreenshotCount = service.PendingScreenshotCount

  member _.CompleteState(body: string, frame: int64) =
    service.CompleteState(body, frame)

  member _.FailState(message: string) = service.FailState message

  member _.CompleteStep(completion: AgentStepCompletion) =
    service.CompleteStep completion

  member _.FailStep(request: StepRequest, message: string) =
    service.FailStep(request, message)

  member _.PublishCrashAndFlush(message: string) =
    service.PublishCrashAndFlush message

  member this.Dispose() = service.Dispose()

  interface IDisposable with
    member this.Dispose() = this.Dispose()

module internal AgentHost =
  type AgentHostFailure = {
    Server: AgentServer voption
    ActiveStep: StepRequest voption
    ShotBatch: ResizeArray<ScreenshotWaiter>
    Message: string
  }

  type AgentHostControls = {
    ActiveServer: AgentServer
    Pause: unit -> unit
    Resume: unit -> unit
    BeginStep: StepRequest -> bool
  }

  let serverQuit(serverOpt: AgentServer voption) =
    serverOpt |> ValueOption.exists(fun server -> server.QuitRequested)

  let consoleLog (level: AgentLogLevel) (message: string) =
    AgentLog.console(level, message)

  let profilerSnapshot(profilerOpt: FrameProfiler voption) =
    profilerOpt |> ValueOption.map(fun profiler -> profiler.Snapshot)

  let writePngFile(path: string, png: byte[]) =
    match Path.GetDirectoryName path with
    | null
    | "" -> ()
    | dir -> Directory.CreateDirectory(dir) |> ignore

    File.WriteAllBytes(path, png)

  let failAgent(args: AgentHostFailure) =
    match args.Server with
    | ValueSome server ->
      args.ActiveStep
      |> ValueOption.iter(fun request -> server.FailStep(request, args.Message))

      if args.ShotBatch.Count > 0 then
        server.FailScreenshots(args.ShotBatch, args.Message)
        args.ShotBatch.Clear()
    | ValueNone -> ()

  [<Struct>]
  type StatePublishArgs<'T> = {
    Server: AgentServer
    Serialize: ('T -> string) voption
    State: 'T
    Frame: int64
  }

  let trySerializeState(args: StatePublishArgs<'T>, serialize: 'T -> string) =
    try
      args.Server.CompleteState(serialize args.State, args.Frame)
    with ex ->
      args.Server.FailState(string ex)

  let fulfillState(args: StatePublishArgs<'T>) =
    if args.Server.HasPendingState then
      args.Serialize
      |> ValueOption.iter(fun serialize -> trySerializeState(args, serialize))

  let drainControls(controls: AgentHostControls) =
    let mutable keepDraining = true

    while keepDraining do
      match controls.ActiveServer.TryDequeueControl() with
      | ValueSome AgentControlMsg.Pause -> controls.Pause()
      | ValueSome AgentControlMsg.Resume -> controls.Resume()
      | ValueSome(AgentControlMsg.Step request) ->
        if controls.BeginStep request then
          keepDraining <- false
        else
          controls.ActiveServer.FailStep(request, "step_in_progress")
      | ValueNone -> keepDraining <- false
