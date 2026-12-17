namespace Mibo.VisualTests

open System
open System.Collections.Generic
open System.Diagnostics
open System.Runtime.ExceptionServices
open System.Threading
open System.Threading.Tasks

/// <summary>
/// Configuration for <see cref="M:Mibo.VisualTests.MainThreadGpuDispatcher.runOnMainThread"/>.
/// </summary>
[<Struct>]
type MainThreadGpuConfig<'Ctx> = {
  /// <summary>Creates the GPU context on the OS main thread.</summary>
  Init: unit -> 'Ctx
  /// <summary>Disposes the GPU context on the OS main thread.</summary>
  Cleanup: 'Ctx -> unit
  /// <summary>Pumps OS/window events on idle 16 ms wait slices.</summary>
  PollEvents: 'Ctx -> unit
  /// <summary>Maximum wall-clock time before the watchdog aborts the pump.</summary>
  Timeout: TimeSpan
}

/// <summary>
/// Main-thread GPU dispatcher with zero sync-over-async calls.
/// Worker threads enqueue GPU work via <see cref="M:Mibo.VisualTests.MainThreadGpuDispatcher`1.Enqueue"/>
/// and await a typed <see cref="T:System.Threading.Tasks.Task`1"/>.
/// The OS main thread drains the queue synchronously using a wait handle with
/// a bounded idle slice and a suite watchdog timeout.
/// </summary>
[<Sealed>]
type MainThreadGpuDispatcher<'Ctx> internal (ctx: 'Ctx, ownerThreadId: int) =

  let gate = obj()
  let queue = Queue<Action<'Ctx>>()
  let wakeEvent = new AutoResetEvent(false)
  let mutable completed = false
  let mutable wakeDisposed = false

  /// <summary>
  /// Enqueues <paramref name="work"/> for the OS main thread and returns a
  /// typed task for its result. Fails fast with
  /// <see cref="T:System.InvalidOperationException"/> if called re-entrantly
  /// from the OS main thread.
  /// </summary>
  member _.Enqueue<'T>(work: 'Ctx -> 'T) : Task<'T> =
    if Environment.CurrentManagedThreadId = ownerThreadId then
      raise(
        InvalidOperationException(
          "Cannot enqueue GPU work from the OS main thread; that would deadlock."
        )
      )

    let tcs =
      TaskCompletionSource<'T>(
        TaskCreationOptions.RunContinuationsAsynchronously
      )

    let action =
      Action<'Ctx>(fun context ->
        try
          tcs.SetResult(work context)
        with ex ->
          tcs.SetException(ex))

    let mutable accepted = false
    Monitor.Enter(gate)

    try
      if not completed then
        queue.Enqueue(action)
        accepted <- true

        if not wakeDisposed then
          wakeEvent.Set() |> ignore
    finally
      Monitor.Exit(gate)

    if not accepted then
      tcs.SetException(ObjectDisposedException("MainThreadGpuDispatcher"))

    tcs.Task

  member internal _.Complete() : unit =
    Monitor.Enter(gate)

    try
      completed <- true

      if not wakeDisposed then
        wakeEvent.Set() |> ignore
    finally
      Monitor.Exit(gate)

  member private _.TryDequeue() : Action<'Ctx> voption =
    Monitor.Enter(gate)

    try
      if queue.Count > 0 then
        ValueSome(queue.Dequeue())
      else
        ValueNone
    finally
      Monitor.Exit(gate)

  member private _.IsDone() : bool =
    Monitor.Enter(gate)

    try
      completed && queue.Count = 0
    finally
      Monitor.Exit(gate)

  member internal this.Pump
    (pollEvents: 'Ctx -> unit, timeout: TimeSpan)
    : bool =
    let sw = Stopwatch.StartNew()

    let rec drain() =
      match this.TryDequeue() with
      | ValueSome item ->
        item.Invoke(ctx)
        drain()
      | ValueNone -> ()

    let mutable timedOut = false

    while not timedOut && not(this.IsDone()) do
      drain()

      if not(this.IsDone()) then
        if sw.Elapsed >= timeout then
          timedOut <- true
        else if not(wakeEvent.WaitOne(16)) then
          pollEvents ctx

    if not timedOut then
      drain()

    not timedOut

  member internal _.DisposeWaitHandle() : unit =
    Monitor.Enter(gate)

    try
      completed <- true

      if not wakeDisposed then
        wakeDisposed <- true
        wakeEvent.Dispose()
    finally
      Monitor.Exit(gate)

/// <summary>Main-thread entry point for the GPU dispatcher.</summary>
module MainThreadGpuDispatcher =

  /// <summary>Default watchdog timeout for one visual test run.</summary>
  let defaultTimeout = TimeSpan.FromMinutes(2.0)

  /// <summary>
  /// Creates the GPU context on the OS main thread, runs
  /// <paramref name="runTests"/> on a thread-pool worker, pumps GPU work
  /// synchronously on the OS main thread, and runs cleanup on the OS main
  /// thread in <c>finally</c>. Uses zero <c>GetAwaiter().GetResult()</c> or
  /// blocking <c>Task</c> waits.
  /// </summary>
  let runOnMainThread
    (
      config: MainThreadGpuConfig<'Ctx>,
      runTests: MainThreadGpuDispatcher<'Ctx> -> int
    ) : int =
    let ownerThreadId = Environment.CurrentManagedThreadId
    let ctx = config.Init()
    let dispatcher = MainThreadGpuDispatcher<'Ctx>(ctx, ownerThreadId)

    let mutable exitCode = 1
    let mutable runnerError: exn voption = ValueNone

    try
      let queued =
        ThreadPool.QueueUserWorkItem(fun _ ->
          try
            try
              exitCode <- runTests dispatcher
            with ex ->
              runnerError <- ValueSome ex
          finally
            dispatcher.Complete())

      if not queued then
        raise(
          InvalidOperationException(
            "Failed to queue test runner on ThreadPool."
          )
        )

      let finishedInTime = dispatcher.Pump(config.PollEvents, config.Timeout)

      if not finishedInTime then
        raise(
          TimeoutException(
            $"Visual test run exceeded watchdog timeout of {config.Timeout.TotalSeconds:F0}s."
          )
        )

      match runnerError with
      | ValueSome ex ->
        ExceptionDispatchInfo.Capture(ex).Throw()
        1
      | ValueNone -> exitCode
    finally
      dispatcher.DisposeWaitHandle()
      config.Cleanup ctx
