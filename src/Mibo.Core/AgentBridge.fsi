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
/// Use <see cref="P:Mibo.Elmish.AgentOptions.defaults"/> as a starting value and
/// validate with <see cref="M:Mibo.Elmish.AgentOptions.validate"/>.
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
  /// output and Warning and Error to standard error. The bridge calls a custom
  /// sink from several threads, so the sink must be thread-safe. The bridge
  /// ignores exceptions from the sink.
  /// </summary>
  Log: (AgentLogLevel -> string -> unit) voption
}

/// <summary>Validation failures for agent bridge options.</summary>
[<RequireQualifiedAccess>]
type AgentOptionsError =
  /// <summary>The pinned port is outside 0..65535.</summary>
  | PortOutOfRange of port: int
  /// <summary>MaxPendingInputs is less than 1.</summary>
  | MaxPendingInputsOutOfRange of value: int
  /// <summary>DriverLeaseSeconds is less than 1.</summary>
  | DriverLeaseSecondsOutOfRange of value: int
  /// <summary>The screenshot root is blank.</summary>
  | ScreenshotRootBlank
  /// <summary>The screenshot root is not a valid path.</summary>
  | ScreenshotRootInvalid of detail: string

/// <summary>Default values and helpers for agent bridge options.</summary>
module AgentOptions =
  /// <summary>
  /// Default agent bridge options. The bridge is inactive until a host wires it.
  /// </summary>
  val defaults: AgentOptions

  /// <summary>
  /// Validates options and returns every failure. The bridge rejects invalid
  /// ports, limits, and screenshot roots instead of clamping or defaulting them.
  /// </summary>
  val validate: options: AgentOptions -> Result<unit, AgentOptionsError list>

  /// <summary>Returns a readable message for one validation failure.</summary>
  val errorMessage: error: AgentOptionsError -> string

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
  /// Reports invalid startup input to <paramref name="log"/> and returns
  /// <c>ValueNone</c> when the bridge is inactive.
  /// </summary>
  /// <remarks>
  /// Invalid flags, environment values, or options are reported to the log
  /// callback that the host supplies and the bridge stays inactive. The
  /// function does not throw for bad startup input.
  /// </remarks>
  /// <param name="log">Receives one message for each startup error.</param>
  /// <param name="config">Program-level agent configuration, or <c>ValueNone</c>.</param>
  val resolve:
    log: (AgentLogLevel -> string -> unit) ->
    config: AgentConfig voption ->
      AgentStartup voption

/// <summary>One pending host step request from <c>POST /step</c>.</summary>
[<AllowNullLiteral>]
[<Sealed>]
type internal StepRequest =
  class
    /// <summary>Requested host frame count, from 1 to 600.</summary>
    member Frames: int
    /// <summary>Constant simulated delta for each host frame.</summary>
    member Dt: TimeSpan
  end

/// <summary>Control messages drained by the game thread.</summary>
type internal AgentControlMsg =
  | Pause
  | Resume
  | Step of StepRequest

/// <summary>One pending screenshot request from <c>GET /screenshot</c>.</summary>
[<AllowNullLiteral>]
[<Sealed>]
type internal ScreenshotWaiter = class end

/// <summary>Construction arguments for the agent server.</summary>
[<Struct>]
type internal AgentServerArgs = {
  /// <summary>Effective agent bridge options.</summary>
  Options: AgentOptions
  /// <summary>Synthetic input overlay, or <c>ValueNone</c> when input is disabled.</summary>
  Overlay: InputOverlay voption
  /// <summary>Whether a game-state serializer is registered for <c>GET /state</c>.</summary>
  HasState: bool
  /// <summary>Backend name of the host. <c>GET /llms.txt</c> does not publish it.</summary>
  Backend: string
  /// <summary>Runtime name of the host. <c>GET /llms.txt</c> does not publish it.</summary>
  Runtime: string
}

/// <summary>Frame statistics published to HTTP readers.</summary>
[<Struct>]
type internal AgentFrameStats = {
  /// <summary>Completed host frames since start.</summary>
  Frame: int64
  /// <summary>Host simulation time.</summary>
  TotalTime: TimeSpan
  /// <summary>Whether the simulation is paused.</summary>
  Paused: bool
  /// <summary>Current back-buffer width.</summary>
  Width: int
  /// <summary>Current back-buffer height.</summary>
  Height: int
  /// <summary>Latest profiler snapshot, if a profiler is installed.</summary>
  Profiler: FrameStats voption
}

/// <summary>The result of one completed host step request.</summary>
[<Struct>]
type internal AgentStepCompletion = {
  /// <summary>The request that was completed.</summary>
  Request: StepRequest
  /// <summary>Completed host frames since start.</summary>
  Frame: int64
  /// <summary>Number of host frames that actually advanced.</summary>
  StepsExecuted: int
  /// <summary>Whether the game requested quit during the step.</summary>
  ShouldQuit: bool
  /// <summary>Host simulation time.</summary>
  TotalTime: TimeSpan
  /// <summary>Whether the game is paused after the step.</summary>
  Paused: bool
}

/// <summary>One captured PNG and the screenshot waiters it completes.</summary>
[<Struct>]
type internal AgentScreenshotBatch = {
  /// <summary>Waiters drained for this frame.</summary>
  Waiters: ResizeArray<ScreenshotWaiter>
  /// <summary>Encoded PNG bytes.</summary>
  Png: byte[]
  /// <summary>Frame width in pixels.</summary>
  Width: int
  /// <summary>Frame height in pixels.</summary>
  Height: int
  /// <summary>Completed host frame index.</summary>
  Frame: int64
}

/// <summary>
/// Authenticated loopback HTTP and SSE server for the Mibo agent bridge.
/// </summary>
/// <remarks>
/// The server binds only <c>127.0.0.1</c>. Every request requires a valid
/// <c>Host</c> and no <c>Origin</c>. Every route except <c>GET /llms.txt</c>
/// requires the per-run session token. The game thread drains control and
/// screenshot queues without locks.
/// </remarks>
type internal AgentServer =
  /// <summary>
  /// Creates the server, resolves the screenshot root, generates the session
  /// token, and binds the loopback listener. Accepting starts in
  /// <see cref="M:Mibo.Elmish.AgentServer.StartListening"/>.
  /// </summary>
  /// <param name="args">Construction arguments for the server.</param>
  /// <exception cref="T:System.ArgumentException">
  /// Thrown when options fail validation.
  /// </exception>
  /// <exception cref="T:System.Net.Sockets.SocketException">
  /// Thrown when a pinned port is busy or binding fails. The default port falls
  /// back to an OS-assigned port only on <c>AddressAlreadyInUse</c>.
  /// </exception>
  new: args: AgentServerArgs -> AgentServer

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
  member UpdateStats: stats: AgentFrameStats -> unit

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
  member CompleteScreenshots: batch: AgentScreenshotBatch -> unit

  /// <summary>Fails all pending waiters in <paramref name="batch"/>.</summary>
  member FailScreenshots:
    batch: ResizeArray<ScreenshotWaiter> * message: string -> unit

  /// <summary>Whether at least one <c>GET /state</c> request is waiting for the next frame snapshot.</summary>
  member HasPendingState: bool

  /// <summary>Number of <c>GET /state</c> requests currently waiting on the active pending state slot.</summary>
  member PendingStateWaiterCount: int

  /// <summary>Number of screenshot waiters currently queued.</summary>
  member PendingScreenshotCount: int

  /// <summary>Completes waiting <c>GET /state</c> requests with one serialized state snapshot.</summary>
  member CompleteState: body: string * frame: int64 -> unit

  /// <summary>Fails waiting <c>GET /state</c> requests.</summary>
  member FailState: message: string -> unit

  /// <summary>Completes the active step after the final draw.</summary>
  member CompleteStep: completion: AgentStepCompletion -> unit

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

/// <summary>Shared helpers for agent-enabled hosts.</summary>
module internal AgentHost =
  /// <summary>Failure state passed to the shared agent host failure helper.</summary>
  type internal AgentHostFailure = {
    /// <summary>The server, or <c>ValueNone</c> when the bridge is inactive.</summary>
    Server: AgentServer voption
    /// <summary>The active step, or <c>ValueNone</c>.</summary>
    ActiveStep: StepRequest voption
    /// <summary>Pending screenshot waiters.</summary>
    ShotBatch: ResizeArray<ScreenshotWaiter>
    /// <summary>The failure message.</summary>
    Message: string
  }

  /// <summary>Control callbacks used by the shared control queue drain.</summary>
  type internal AgentHostControls = {
    /// <summary>The active server.</summary>
    ActiveServer: AgentServer
    /// <summary>Pauses the host simulation.</summary>
    Pause: unit -> unit
    /// <summary>Resumes the host simulation.</summary>
    Resume: unit -> unit
    /// <summary>Starts a step request. Returns false when a step is active.</summary>
    BeginStep: StepRequest -> bool
  }

  /// <summary>Returns whether the agent server has requested shutdown.</summary>
  val serverQuit: serverOpt: AgentServer voption -> bool
  /// <summary>Writes an agent log message to standard output or standard error.</summary>
  val consoleLog: level: AgentLogLevel -> message: string -> unit
  /// <summary>Returns the latest profiler snapshot, if a profiler is installed.</summary>
  val profilerSnapshot: profilerOpt: FrameProfiler voption -> FrameStats voption
  /// <summary>Writes PNG bytes and creates the parent directory when needed.</summary>
  val writePngFile: path: string * png: byte[] -> unit
  /// <summary>Fails active step and screenshot waiters with one message.</summary>
  val failAgent: args: AgentHostFailure -> unit

  /// <summary>Arguments passed to <see cref="M:Mibo.Elmish.AgentHost.fulfillState``1"/>.</summary>
  [<Struct>]
  type internal StatePublishArgs<'T> = {
    /// <summary>The active server.</summary>
    Server: AgentServer
    /// <summary>Optional caller-supplied serializer.</summary>
    Serialize: ('T -> string) voption
    /// <summary>Current model or forced frame.</summary>
    State: 'T
    /// <summary>Completed host frame index.</summary>
    Frame: int64
  }

  /// <summary>Drains queued control messages through host callbacks.</summary>
  val drainControls: controls: AgentHostControls -> unit

  /// <summary>Serializes and completes a pending <c>GET /state</c> request when one is waiting.</summary>
  val fulfillState: args: StatePublishArgs<'T> -> unit
