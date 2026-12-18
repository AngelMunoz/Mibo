namespace Mibo.Adaptive

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Diagnostics
open System.Runtime.ExceptionServices
open System.Threading
open System.Threading.Tasks
open Mibo.Elmish
open Mibo.Diagnostics

/// <summary>
/// One step's worth of simulation produced by
/// <see cref="M:Mibo.Adaptive.AdaptiveHeadless`1.RunAsync"/>: the game time
/// and the forced frame of the step.
/// </summary>
[<Struct>]
type StepOutcome<'Frame> = {
  /// <summary>The total and per-step elapsed time of the step.</summary>
  GameTime: GameTime

  /// <summary>The forced frame of the step.</summary>
  Frame: 'Frame
}

/// <summary>
/// Runs an adaptive program with explicit frame stepping.
/// </summary>
/// <remarks>
/// <para>
/// The runner owns the frame boundary. Each
/// <see cref="M:Mibo.Adaptive.AdaptiveHeadless`1.Step"/>:
/// (1) applies cross-thread posts, drains the next-frame lane and the
/// pre-step lane (subscription events, e.g. input) at the frame boundary,
/// then compares the program's subscription projection against the attached
/// table,
/// (2) writes the current game time into the time root (once, or once per
/// fixed step when <see cref="F:Mibo.Adaptive.AdaptiveProgram`1.FixedStep"/> is set),
/// (3) runs the program's <c>Update</c> phase,
/// (4) drains the intent queue until empty — posted work runs in post
/// order, and work posted during the drain runs in the same drain (after
/// each sub-step's <c>Update</c> under fixed-step),
/// (5) forces the frame builder — the frame's projections recompute exactly
/// once if any of their dependencies moved, and not at all otherwise — and
/// (6) notifies the observers with the forced frame. Draw code reads the
/// returned frame: reads are O(1) until the next write.
/// </para>
/// <para>
/// Before the first step, the runner drains the intent queue once at startup,
/// right after <c>Init</c> returns and before the first frame is forced: work
/// <c>Init</c> posted through its context runs before the first frame, like
/// the <c>Cmd</c> returned from the MVU <c>init</c> function.
/// </para>
/// <para>
/// The adaptive graph is confined to the thread that creates it: no locks,
/// allocation-free steady state. The runner
/// creates the graph lazily on the first user — the thread that first calls
/// <c>Step</c>/<c>StepN</c>/<c>StepUntil</c>/<c>Run</c>, or the dedicated game
/// thread of <c>RunAsync</c>. All graph work then happens on that thread.
/// Cross-thread writes go through <c>cval.Post</c> — drained by
/// <c>Posting.pump</c> at the start of every step — and external work goes
/// through <see cref="P:Mibo.Adaptive.AdaptiveContext.Intents"/> (the post
/// lane is thread-safe; the runner drains it after <c>Update</c>).
/// </para>
/// </remarks>
type AdaptiveHeadless<'Frame> =
  new:
    program: AdaptiveProgram<'Frame> *
    ?width: int *
    ?height: int *
    ?context: GameContext *
    ?profiler: FrameProfiler ->
      AdaptiveHeadless<'Frame>

  /// <summary>Whether the runner has received an exit request.</summary>
  member ShouldQuit: bool
  /// <summary>Total elapsed virtual time.</summary>
  member GameTime: GameTime
  /// <summary>The last forced frame. Valid after the first <see cref="M:Mibo.Adaptive.AdaptiveHeadless`1.Step"/>.</summary>
  member Frame: 'Frame
  /// <summary>
  /// Builds the graph and attaches subscriptions without running a simulation
  /// frame. Hosts call this before serving agent requests.
  /// </summary>
  member Initialize: unit -> unit
  /// <summary>
  /// Advance the program by one frame and return the forced frame.
  /// </summary>
  /// <param name="elapsed">Frame delta (e.g. <c>TimeSpan.FromMilliseconds(16)</c> for 60fps). Negative values are clamped to zero.</param>
  /// <remarks>
  /// <para>
  /// When <see cref="F:Mibo.Adaptive.AdaptiveProgram`1.FixedStep"/> is set, the
  /// frame delta is converted into zero or more fixed-size steps: the time root
  /// is written, <c>Update</c> runs, and the intent queue drains until empty
  /// once per step. The frame is forced once at the end regardless, so
  /// intermediate steps are integrated but not observed by the frame. This
  /// mirrors the MVU <c>TickFrame</c> fixed-step loop, calling <c>Update</c>
  /// instead of dispatching a mapped message. The next-frame lane drains once
  /// per Step at the boundary — never per sub-step.
  /// </para>
  /// <para>
  /// This mutates the runner's internal state (time root, program roots, frame).
  /// Do not mix <c>Step</c>/<c>StepN</c>/<c>StepUntil</c> with <c>Run</c>/<c>RunAsync</c> on the same runner
  /// — they all advance the simulation and using them together will produce simulation corruption.
  /// </para>
  /// </remarks>
  member Step: elapsed: TimeSpan -> 'Frame
  /// <summary>Advance the simulation by N frames and return the last forced frame.</summary>
  /// <param name="count">Number of frames to run.</param>
  /// <param name="elapsed">Frame delta per step.</param>
  /// <remarks>
  /// This mutates the runner's internal state. Do not mix with <c>Run</c>/<c>RunAsync</c>
  /// on the same runner — they all advance the simulation and using them together
  /// will produce simulation corruption.
  /// </remarks>
  member StepN: count: int * elapsed: TimeSpan -> 'Frame

  /// <summary>Advance until a predicate on the forced frame returns true.</summary>
  /// <param name="predicate">Condition to check after each frame.</param>
  /// <param name="elapsed">Frame delta per step.</param>
  /// <param name="maxFrames">Safety limit to prevent infinite loops.</param>
  /// <returns>True if predicate was met, false if maxFrames was reached.</returns>
  /// <remarks>
  /// This mutates the runner's internal state. Do not mix with <c>Run</c>/<c>RunAsync</c>
  /// on the same runner — they all advance the simulation and using them together
  /// will produce simulation corruption.
  /// </remarks>
  member StepUntil:
    predicate: ('Frame -> bool) *
    elapsed: TimeSpan *
    [<OptionalArgument; Struct>] maxFrames: int voption ->
      bool

  /// <summary>Run the simulation synchronously, yielding each frame as a sequence.</summary>
  /// <param name="interval">Tick interval (e.g. <c>TimeSpan.FromMilliseconds(16)</c> for 60fps).</param>
  /// <param name="ct">Optional cancellation token to stop the loop early.</param>
  /// <returns>A sequence of <c>(GameTime * 'Frame)</c> snapshots, paced by the interval.</returns>
  /// <remarks>
  /// Uses a spin-wait with <c>Thread.Sleep(1)</c> to pace the loop. This is the standard
  /// pattern for game servers — the <c>Stopwatch</c> controls timing precision while
  /// <c>Sleep</c> yields the CPU between ticks.
  /// <para>
  /// This advances the runner's internal state. Do not mix with <c>Step</c>/<c>StepN</c>/<c>StepUntil</c>
  /// on the same runner — they all advance the simulation and using them together
  /// will produce simulation corruption.
  /// </para>
  /// </remarks>
  member Run:
    interval: TimeSpan *
    [<OptionalArgument; Struct>] ct: CancellationToken voption ->
      struct (GameTime * 'Frame) seq

  /// <summary>
  /// Thread-safe external injection: posts work to the post lane, where it
  /// runs on the owner thread at the next post drain, in post order, drained
  /// until empty, before the frame is forced. For work posted after
  /// initialization, that drain follows the next step's <c>Update</c> (after
  /// each sub-step's <c>Update</c> under fixed-step); for work posted before
  /// the first step, it is the startup drain, right after <c>Init</c> and
  /// before the first frame is forced. A
  /// convenience for foreign code (tests, network callbacks, AI drivers) that
  /// holds the runner but not the Update context: the same as
  /// <see cref="M:Mibo.Adaptive.IntentQueue.post"/>.
  /// </summary>
  member Post: work: (unit -> unit) -> unit

  /// <summary>Run the simulation asynchronously, yielding each frame as an async enumerable.</summary>
  /// <param name="interval">Tick interval.</param>
  /// <param name="ct">Optional cancellation token to stop the loop.</param>
  /// <returns>An async sequence of <see cref="T:Mibo.Adaptive.StepOutcome`1"/> snapshots: the game time and the forced frame of each step.</returns>
  /// <remarks>
  /// <para>
  /// The world loop runs on a dedicated background game thread — the graph is
  /// confined to its creating thread, and async continuation threads are not it.
  /// The async enumerable is a consumer of that thread: it receives the
  /// outcomes the loop produces, in order. The <c>for .. in</c> syntax in F# 8+
  /// can iterate over <c>IAsyncEnumerable</c> directly:
  /// <code>
  /// for outcome in world.RunAsync hz30 do
  ///   render outcome.Frame
  /// </code>
  /// The consumer renders the packed frame — it never touches the world's
  /// graph. Background work started with
  /// <see cref="M:Mibo.Adaptive.IntentQueue.postTask`1"/> / <c>postAsync</c>
  /// runs off the world thread, and its completion posts back into the world's
  /// intent queue (thread-safe) and runs at the next post drain on the game
  /// thread.
  /// </para>
  /// <para>
  /// At most one enumerator may consume a runner at a time: a second
  /// <c>GetAsyncEnumerator</c> while one is active throws. An exception on the
  /// game thread (from <c>Init</c>, <c>Update</c>, or a projection) is not
  /// thrown on the background thread — it is stored and rethrown from
  /// <c>MoveNextAsync</c> so the consumer sees a normal error.
  /// </para>
  /// <para>
  /// This advances the runner's internal state. Do not mix with <c>Step</c>/<c>StepN</c>/<c>StepUntil</c>
  /// on the same runner — they all advance the simulation and using them together
  /// will produce simulation corruption.
  /// </para>
  /// </remarks>
  member RunAsync:
    interval: TimeSpan *
    [<OptionalArgument; Struct>] ct: CancellationToken voption ->
      IAsyncEnumerable<StepOutcome<'Frame>>

  /// <summary>Detach all subscriptions, dispose program disposables and observers, and clean up resources.</summary>
  member Dispose: unit -> unit
  interface IDisposable
