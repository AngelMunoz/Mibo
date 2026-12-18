namespace Mibo.Elmish

open System
open System.Threading.Tasks

/// <summary>
/// Represents a side effect that can dispatch messages to the Elmish runtime.
/// </summary>
/// <remarks>
/// Effects are the building blocks of commands. They are executed asynchronously
/// by the runtime and can dispatch one or more messages back to the update loop.
/// </remarks>
/// <example>
/// <code>
/// let myEffect = Effect&lt;MyMsg&gt;(fun dispatch -&gt;
///     // Do some side effect work
///     dispatch (DataLoaded result)
/// )
/// </code>
/// </example>
type Effect<'Msg> = delegate of ('Msg -> unit) -> unit

/// <summary>
/// Represents a command that produces side effects in the Elmish runtime.
/// </summary>
/// <remarks>
/// Commands are returned from <c>init</c> and <c>update</c> functions to schedule
/// side effects that run outside the pure update cycle. They can dispatch
/// messages back into the runtime, either immediately or deferred.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Cmd<'Msg> =
  /// No-op command (use <see cref="M:Mibo.Elmish.Cmd.none"/>)
  | Empty
  /// A message to dispatch directly without wrapping in an effect
  | Msg of msg: 'Msg
  /// Single effect to execute
  | Single of single: Effect<'Msg>
  /// Multiple effects to execute in this frame
  | Batch of batch: Effect<'Msg>[]
  /// Effects deferred until the next frame begins
  | DeferNextFrame of batch: Effect<'Msg>[]
  /// Combination of immediate and deferred effects
  | NowAndDeferNextFrame of now: Effect<'Msg>[] * next: Effect<'Msg>[]
  /// Signals the runtime to exit after this frame
  | Quit

/// <summary>
/// Functions for creating and composing Elmish commands.
/// </summary>
/// <remarks>
/// Commands encapsulate side effects and allow message dispatch back to the update loop.
/// Use commands for async operations, timer callbacks, or any impure work.
/// </remarks>
module Cmd =
  /// <summary>An empty command that does nothing. Use when no side effects are needed.</summary>
  val none: Cmd<'Msg>
  /// <summary>Signals the runtime to exit after the current frame completes.</summary>
  val signalExit: Cmd<'Msg>
  /// <summary>Wraps a raw effect delegate into a command.</summary>
  val inline ofEffect: eff: Effect<'Msg> -> Cmd<'Msg>
  /// <summary>
  /// Creates a command that immediately dispatches the given message.
  /// </summary>
  /// <remarks>
  /// Useful for triggering follow-up messages from within the update cycle.
  /// </remarks>
  val inline ofMsg: msg: 'Msg -> Cmd<'Msg>
  /// <summary>
  /// Defer command execution until the next frame.
  /// </summary>
  /// <remarks>
  /// In the runtime, deferred commands are executed at the start of the next frame,
  /// before <c>Tick</c> is enqueued. This is useful for avoiding infinite update loops
  /// or for scheduling work that should happen after the current frame completes.
  /// </remarks>
  val inline deferNextFrame: cmd: Cmd<'Msg> -> Cmd<'Msg>
  /// <summary>
  /// Map a command producing messages of type 'A into a command producing messages of type 'Msg.
  /// </summary>
  /// <remarks>
  /// This is the command equivalent of <see cref="M:Mibo.Elmish.Sub.map"/> and is required for parent-child composition
  /// in nested Elmish architectures where child modules have their own message types.
  /// </remarks>
  val map: f: ('A -> 'Msg) -> cmd: Cmd<'A> -> Cmd<'Msg>
  /// <summary>
  /// Combines multiple commands into a single command.
  /// </summary>
  /// <remarks>
  /// Commands are merged efficiently, preserving the distinction between
  /// immediate and deferred effects. Use this when returning multiple commands
  /// from a single update branch.
  /// </remarks>
  val batch: cmds: Cmd<'Msg> seq -> Cmd<'Msg>
  val batch2: a: Cmd<'Msg> * b: Cmd<'Msg> -> Cmd<'Msg>
  val batch3: a: Cmd<'Msg> * b: Cmd<'Msg> * c: Cmd<'Msg> -> Cmd<'Msg>

  val batch4:
    a: Cmd<'Msg> * b: Cmd<'Msg> * c: Cmd<'Msg> * d: Cmd<'Msg> -> Cmd<'Msg>

  /// Creates a command from an F# async workflow.
  ///
  /// The async is started immediately and the result is mapped to a message.
  /// If the async throws, the error handler is invoked instead.
  ///
  /// ## Example
  /// ```fsharp
  /// Cmd.ofAsync (loadDataAsync url) DataLoaded LoadError
  /// ```
  val ofAsync:
    task: Async<'T> ->
    ofSuccess: ('T -> 'Msg) ->
    ofError: (exn -> 'Msg) ->
      Cmd<'Msg>

  /// <summary>
  /// Creates a command from a .NET Task.
  /// </summary>
  /// <remarks>
  /// The arguments are passed separately due to tasks being hot by nature.
  /// This guarantees that the execution is not made in the loop's thread.
  /// The task result is awaited and mapped to a message.
  /// If the task throws, the error handler is invoked instead.
  /// </remarks>
  /// <example>
  /// <code>
  /// let work url =
  ///   httpClient.GetAsync url
  /// Cmd.ofTask work url ResponseReceived RequestFailed
  /// </code>
  /// </example>
  val ofTask:
    tsk: ('Args -> Task<'T>) ->
    args: 'Args ->
    ofSuccess: ('T -> 'Msg) ->
    ofError: (exn -> 'Msg) ->
      Cmd<'Msg>
