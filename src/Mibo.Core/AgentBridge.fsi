namespace Mibo.Elmish

open System
open System.Threading.Tasks
open Mibo.Diagnostics
open Mibo.Input

/// <summary>
/// Severity of a message from the optional localhost agent bridge.
/// </summary>
[<Struct>]
[<RequireQualifiedAccess>]
type AgentLogLevel =
  /// <summary>An informational message.</summary>
  | Info
  /// <summary>A warning message.</summary>
  | Warning
  /// <summary>An error message.</summary>
  | Error
  /// <summary>A debug message. The bridge sends debug messages only when Verbose is true.</summary>
  | Debug

/// <summary>
/// Options for the optional localhost agent bridge.
/// </summary>
/// <remarks>
/// Use <see cref="P:Mibo.Elmish.AgentOptions.defaults"/> as a starting value.
/// A <c>ValueNone</c> port binds port 17420 and falls back to an OS-assigned
/// port when 17420 is busy. <c>ValueSome 0</c> requests an OS-assigned port.
/// <c>ValueSome n</c> pins port <c>n</c> and fails when <c>n</c> is busy.
/// </remarks>
type AgentOptions = {
  /// <summary>
  /// Loopback port. <c>ValueNone</c> tries 17420, then an OS-assigned port.
  /// <c>ValueSome 0</c> uses an OS-assigned port. <c>ValueSome n</c> pins port <c>n</c>.
  /// </summary>
  Port: int voption
  /// <summary>Start the simulation paused. The game still draws and serves HTTP. Default: false.</summary>
  StartPaused: bool
  /// <summary>
  /// Root directory for <c>GET /screenshot?path=</c> writes. <c>ValueNone</c>
  /// uses <c>Path.Combine(Path.GetTempPath(), "mibo-agent", ProcessId)</c>.
  /// </summary>
  ScreenshotRoot: string voption
  /// <summary>Maximum pending synthetic input operations. Default: 256.</summary>
  MaxPendingInputs: int
  /// <summary>Idle lifetime of a claimed driver lease, in seconds. Default: 30.</summary>
  DriverLeaseSeconds: int
  /// <summary>Log every HTTP request line and status at Debug level. Default: false.</summary>
  Verbose: bool
  /// <summary>
  /// Optional log sink. <c>ValueNone</c> writes Info and Debug to standard
  /// output and Warning and Error to standard error. The bridge serializes
  /// calls and ignores exceptions from the sink.
  /// </summary>
  Log: (AgentLogLevel -> string -> unit) voption
}

/// <summary>Default values and helpers for agent bridge options.</summary>
module AgentOptions =
  /// <summary>
  /// Default agent bridge options. The bridge is inactive until a host wires it.
  /// </summary>
  val defaults: AgentOptions

/// <summary>
/// Program-level agent bridge configuration. <c>RequireFlag</c> selects
/// activation by <c>--agent</c>, <c>MIBO_AGENT</c>, or an explicit host call.
/// </summary>
type AgentConfig = {
  /// <summary>Base options for the bridge.</summary>
  Options: AgentOptions
  /// <summary>
  /// When true, the bridge starts only with <c>--agent</c> or
  /// <c>MIBO_AGENT=1/true</c>. When false, the bridge starts with Options and
  /// ignores activation flags and environment variables.
  /// </summary>
  RequireFlag: bool
}

/// <summary>Resolved startup state for the agent bridge.</summary>
type internal AgentStartup = {
  /// <summary>Effective options after command-line and environment overrides.</summary>
  Options: AgentOptions
  /// <summary>Whether the host should start with a hidden window.</summary>
  Hidden: bool
}

/// <summary>Resolves command-line flags and environment variables for the agent bridge.</summary>
module internal AgentStartup =
  /// <summary>
  /// Resolves activation from process arguments and environment variables.
  /// Returns <c>ValueNone</c> when the bridge is inactive.
  /// </summary>
  val resolve: config: AgentConfig voption -> AgentStartup voption

  /// <summary>
  /// Resolves activation from explicit arguments and an environment lookup.
  /// Command-line values win over environment values, which win over Options.
  /// </summary>
  val resolveWith:
    args: string[] ->
    getEnv: (string -> string option) ->
    config: AgentConfig voption ->
      AgentStartup voption

/// <summary>Result of one completed host step request.</summary>
type internal AgentStepResult = {
  /// <summary>Completed host simulation frames since start.</summary>
  Frame: int64
  /// <summary>Number of host frames that actually advanced.</summary>
  StepsExecuted: int
  /// <summary>Whether the game requested quit during the step.</summary>
  ShouldQuit: bool
  /// <summary>Host simulation time in milliseconds.</summary>
  TotalTimeMs: float
  /// <summary>Whether the game is paused after the step.</summary>
  Paused: bool
}

/// <summary>Completion of a pending step request.</summary>
type internal AgentStepReply =
  | StepOk of AgentStepResult
  | StepError of string

/// <summary>One pending host step request from <c>POST /step</c>.</summary>
[<AllowNullLiteral>]
[<Sealed>]
type internal StepRequest =
  internal new:
    id: int64 * frames: int * dt: TimeSpan * isAsync: bool -> StepRequest

  /// <summary>Request identifier used in responses and SSE events.</summary>
  member Id: int64
  /// <summary>Requested host frame count, from 1 to 600.</summary>
  member Frames: int
  /// <summary>Constant simulated delta for each host frame.</summary>
  member Dt: TimeSpan
  /// <summary>Whether the HTTP request used <c>async=1</c>.</summary>
  member IsAsync: bool
  /// <summary>
  /// Claims completion once. The first caller gets true; later callers get false.
  /// </summary>
  member TryComplete: unit -> bool
  /// <summary>Internal completion source for the HTTP handler.</summary>
  member internal Completion: TaskCompletionSource<AgentStepReply>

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
type internal ScreenshotWaiter =
  internal new:
    id: int64 * path: string voption * isAsync: bool -> ScreenshotWaiter

  /// <summary>Request identifier used in responses and SSE events.</summary>
  member Id: int64
  /// <summary>Validated canonical output path, or <c>ValueNone</c> for a PNG response.</summary>
  member Path: string voption
  /// <summary>Whether the HTTP request used <c>async=1</c>.</summary>
  member IsAsync: bool
  /// <summary>
  /// Claims completion once. The first caller gets true; later callers get false.
  /// </summary>
  member TryComplete: unit -> bool
  /// <summary>Whether a caller already claimed completion.</summary>
  member internal IsCompleted: bool
  /// <summary>Internal completion source for the HTTP handler.</summary>
  member internal Completion: TaskCompletionSource<ScreenshotReply>

/// <summary>
/// Authenticated loopback HTTP and SSE server for the Mibo agent bridge.
/// </summary>
/// <remarks>
/// The server binds only <c>127.0.0.1</c>. Every request requires a valid
/// <c>Host</c>, no <c>Origin</c>, and the per-run session token. The game
/// thread drains control and screenshot queues without locks.
/// </remarks>
type internal AgentServer =
  /// <summary>
  /// Creates the server, resolves the screenshot root, generates the session
  /// token, and binds the loopback listener. Accepting starts in
  /// <see cref="M:Mibo.Elmish.AgentServer.StartListening"/>.
  /// </summary>
  /// <param name="options">Effective agent bridge options.</param>
  /// <param name="overlay">Synthetic input overlay, or <c>ValueNone</c> when input is disabled.</param>
  /// <param name="backend">Backend name shown by <c>GET /llms.txt</c>.</param>
  /// <param name="runtime">Runtime name shown by <c>GET /llms.txt</c>.</param>
  /// <exception cref="T:System.Net.Sockets.SocketException">
  /// Thrown when a pinned port is busy or binding fails.
  /// </exception>
  new:
    options: AgentOptions *
    overlay: InputOverlay voption *
    backend: string *
    runtime: string ->
      AgentServer

  /// <summary>The bound loopback port.</summary>
  member Port: int
  /// <summary>The per-run session token.</summary>
  member Token: string
  /// <summary>The base URL <c>http://127.0.0.1:&lt;port&gt;</c>.</summary>
  member BaseUrl: string
  /// <summary>The canonical screenshot root for <c>?path=</c> writes.</summary>
  member ScreenshotRoot: string
  /// <summary>Whether <c>POST /quit</c> set the shutdown flag.</summary>
  member QuitRequested: bool
  /// <summary>
  /// Logs the bootstrap line and starts the accept loop. The second call does
  /// nothing.
  /// </summary>
  member StartListening: unit -> unit

  /// <summary>
  /// Publishes frame statistics for HTTP readers. Call once per host frame on
  /// the game thread. The method allocates only when the profiler snapshot changes.
  /// </summary>
  member UpdateStats:
    frame: int64 *
    totalTime: TimeSpan *
    paused: bool *
    width: int *
    height: int *
    profiler: FrameStats voption ->
      unit

  /// <summary>Drains one control message without blocking.</summary>
  member TryDequeueControl: unit -> AgentControlMsg voption
  /// <summary>
  /// Moves pending screenshot waiters into <paramref name="batch"/> without
  /// blocking. Returns the number of waiters added.
  /// </summary>
  member DrainScreenshotWaiters: batch: ResizeArray<ScreenshotWaiter> -> int

  /// <summary>
  /// Completes all waiters in <paramref name="batch"/> with one captured PNG.
  /// Writes requested paths off the game thread and publishes SSE events.
  /// </summary>
  member CompleteScreenshots:
    batch: ResizeArray<ScreenshotWaiter> *
    png: byte[] *
    width: int *
    height: int *
    frame: int64 ->
      unit

  /// <summary>Fails all pending waiters in <paramref name="batch"/>.</summary>
  member FailScreenshots:
    batch: ResizeArray<ScreenshotWaiter> * message: string -> unit

  /// <summary>Completes the active step after the final draw.</summary>
  member CompleteStep:
    request: StepRequest *
    frame: int64 *
    stepsExecuted: int *
    shouldQuit: bool *
    totalTime: TimeSpan *
    paused: bool ->
      unit

  /// <summary>Fails the active step and releases the step slot.</summary>
  member FailStep: request: StepRequest * message: string -> unit
  /// <summary>
  /// Publishes a generic crash event, closes SSE subscribers, waits at most
  /// 250 ms, and never throws.
  /// </summary>
  member PublishCrashAndFlush: message: string -> unit
  /// <summary>Stops the server, fails pending waiters, and logs Stopped. Idempotent.</summary>
  member Dispose: unit -> unit
  interface IDisposable
