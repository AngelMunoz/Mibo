namespace Mibo.Adaptive

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Audio
open Mibo.Input
open Mibo.Elmish
open Mibo.Diagnostics
open Mibo.Windowing

// ─────────────────────────────────────────────────────────────────────────────
// AdaptiveMonoGameGame: the MonoGame-backed host for adaptive programs.
//
// Mirrors MiboGame's structure (ctor config → Initialize → LoadContent →
// Update → Draw → Dispose) but delegates the per-frame simulation to an
// AdaptiveHeadless runner instead of the Elmish message-processing loop.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// The MonoGame-backed adaptive host. Subclasses
/// <c>Microsoft.Xna.Framework.Game</c> and drives an
/// <see cref="T:Mibo.Adaptive.AdaptiveHeadless`1"/> runner from
/// <c>Update</c>/<c>Draw</c>.
/// </summary>
type AdaptiveMonoGameGame<'Frame>(mgProgram: AdaptiveMonoGameProgram<'Frame>) as this
  =
  inherit Game()

  let program = mgProgram.Program

  let graphics =
    new GraphicsDeviceManager(this, GraphicsProfile = GraphicsProfile.HiDef)

  let renderers = ResizeArray<IRenderer<'Frame>>()
  let mutable inputServiceOpt: IInput voption = ValueNone
  let mutable ctxOpt: GameContext voption = ValueNone
  let mutable runnerOpt: AdaptiveHeadless<'Frame> voption = ValueNone
  let mutable audioServiceOpt: AudioService voption = ValueNone
  let mutable serverOpt: AgentServer voption = ValueNone
  let mutable overlayOpt: InputOverlay voption = ValueNone

  let mutable screenshotTarget: MonoGameDiagnostics.OffscreenScreenshot voption =
    ValueNone

  let mutable paused = false
  let mutable activeStep: StepRequest voption = ValueNone
  let mutable stepReadyForDraw = false
  let mutable exitAfterDraw = false
  let mutable frameCount = 0L
  let mutable stepsExecuted = 0
  let mutable lastStepDt = TimeSpan.Zero
  let shotBatch = ResizeArray<ScreenshotWaiter>()

  let startupOpt = AgentStartup.resolve program.Agent

  let profilerOpt = program.Profiler

  let config =
    let resolved =
      List.fold
        (fun c f -> f c)
        GameConfig.defaultConfig
        (List.rev program.Config)

    match startupOpt with
    | ValueSome startup when startup.Hidden -> GameConfig.withHidden resolved
    | _ -> resolved

  do
    graphics.PreferredBackBufferWidth <- config.Width
    graphics.PreferredBackBufferHeight <- config.Height

    MonoGameWindow.ApplyConfig(config, this, graphics)

    graphics.PreparingDeviceSettings.AddHandler(fun _ args ->
      args.GraphicsDeviceInformation.PresentationParameters.RenderTargetUsage <-
        RenderTargetUsage.PreserveContents)

    this.Window.Title <- config.Title
    this.IsMouseVisible <- true

    config.TargetFPS
    |> ValueOption.iter(fun fps ->
      this.IsFixedTimeStep <- true
      this.TargetElapsedTime <- TimeSpan.FromSeconds(1.0 / float fps))

    for configure in List.rev mgProgram.DeviceConfig do
      configure(this, graphics)

  let windowService =
    MonoGameWindow(
      graphics,
      config.MinWidth |> ValueOption.defaultValue 0,
      config.MinHeight |> ValueOption.defaultValue 0
    )

  let serverQuit() =
    match serverOpt with
    | ValueSome server -> server.QuitRequested
    | ValueNone -> false

  let writePngFile (path: string) (png: byte[]) =
    let dir = Path.GetDirectoryName path

    if not(String.IsNullOrEmpty dir) then
      Directory.CreateDirectory(dir) |> ignore

    File.WriteAllBytes(path, png)

  let profilerSnapshot() =
    match profilerOpt with
    | ValueSome profiler -> ValueSome profiler.Snapshot
    | ValueNone -> ValueNone

  let failAgent(message: string) =
    match serverOpt with
    | ValueSome server ->
      activeStep
      |> ValueOption.iter(fun request -> server.FailStep(request, message))

      if shotBatch.Count > 0 then
        server.FailScreenshots(shotBatch, message)
        shotBatch.Clear()
    | ValueNone -> ()

  let drainControls() =
    match serverOpt with
    | ValueSome server ->
      let mutable keepDraining = true

      while keepDraining do
        match server.TryDequeueControl() with
        | ValueSome AgentControlMsg.Pause -> paused <- true
        | ValueSome AgentControlMsg.Resume -> paused <- false
        | ValueSome(AgentControlMsg.Step request) ->
          if activeStep.IsNone then
            paused <- true
            stepsExecuted <- 0
            lastStepDt <- TimeSpan.Zero
            activeStep <- ValueSome request
            keepDraining <- false
          else
            server.FailStep(request, "step_in_progress")
        | ValueNone -> keepDraining <- false
    | ValueNone -> ()

  override _.Initialize() =
    for f in List.rev program.Renderers do
      renderers.Add(f())

    base.Initialize()

  override _.LoadContent() =
    base.LoadContent()

    let ctx =
      GameContext.create(
        this.Window.ClientBounds.Width,
        this.Window.ClientBounds.Height
      )

    ctxOpt <- ValueSome ctx

    MonoGameGameContext.register this ctx

    GameContext.register<IWindow> windowService ctx

    let assets = AssetsService.create this.Content
    GameContext.register<IAssets> assets ctx

    let audio = new AudioService(this.Content)
    GameContext.register<IAudio> audio ctx
    GameContext.register<MonoGameAudio> audio ctx
    GameContext.register<AudioService> audio ctx
    audioServiceOpt <- ValueSome audio

    profilerOpt
    |> ValueOption.iter(fun profiler ->
      GameContext.register<FrameProfiler> profiler ctx)

    if program.HasInput then
      let rawInput = Input.create this

      let inputService =
        match startupOpt with
        | ValueSome startup ->
          let overlay =
            InputOverlay.create (rawInput, startup.Options.MaxPendingInputs)

          overlayOpt <- ValueSome overlay
          overlay :> IInput
        | ValueNone -> rawInput

      GameContext.register<IInput> inputService ctx
      inputServiceOpt <- ValueSome inputService

    for register in List.rev program.ServiceRegistrations do
      register ctx

    let runner = new AdaptiveHeadless<'Frame>(program, context = ctx)

    runnerOpt <- ValueSome runner

    match startupOpt with
    | ValueSome startup ->
      runner.Initialize()
      paused <- startup.Options.StartPaused

      let server =
        new AgentServer(startup.Options, overlayOpt, "monogame", "adaptive")

      server.StartListening()
      serverOpt <- ValueSome server
    | ValueNone -> ()

  override _.Update(gameTime: Microsoft.Xna.Framework.GameTime) =
    base.Update gameTime

    try
      match struct (ctxOpt, runnerOpt) with
      | ValueSome ctx, ValueSome runner ->
        windowService.SyncBackBuffer(this, ctx)

        if activeStep.IsNone then
          drainControls()

        let quitting = runner.ShouldQuit || serverQuit()

        if activeStep.IsNone || not stepReadyForDraw then
          if not quitting || activeStep.IsSome then
            let runOneStep (elapsed: TimeSpan) (tickAudio: bool) =
              inputServiceOpt |> ValueOption.iter(fun svc -> svc.Poll())

              if tickAudio then
                audioServiceOpt
                |> ValueOption.iter(fun audio ->
                  audio.Tick(float32 elapsed.TotalSeconds))

              runner.Step(elapsed) |> ignore
              frameCount <- frameCount + 1L
              lastStepDt <- elapsed
              stepsExecuted <- stepsExecuted + 1

            match activeStep with
            | ValueSome request ->
              let dt = request.Dt
              let mutable remaining = request.Frames

              while remaining > 0 && not(runner.ShouldQuit || serverQuit()) do
                runOneStep dt false
                remaining <- remaining - 1

              paused <- true
              stepReadyForDraw <- true
            | ValueNone when not paused ->
              runOneStep gameTime.ElapsedGameTime true
            | ValueNone -> lastStepDt <- TimeSpan.Zero

        if runner.ShouldQuit || serverQuit() then
          if activeStep.IsSome then
            exitAfterDraw <- true
          else
            this.Exit()

        if gameTime.IsRunningSlowly then
          (match profilerOpt with
           | ValueSome profiler -> profiler.NoteSlowFrame()
           | ValueNone -> ())
      | _ -> ()
    with ex ->
      failAgent(string ex)

      match serverOpt with
      | ValueSome server -> server.PublishCrashAndFlush(string ex)
      | ValueNone -> ()

      reraise()

  override _.Draw(gameTime: Microsoft.Xna.Framework.GameTime) =
    base.Draw gameTime

    try
      match struct (ctxOpt, runnerOpt) with
      | ValueSome ctx, ValueSome runner ->
        let drawElapsed =
          if paused then
            if stepsExecuted > 0 then lastStepDt else TimeSpan.Zero
          else
            runner.GameTime.ElapsedGameTime

        let drawTime = {
          runner.GameTime with
              ElapsedGameTime = drawElapsed
        }

        let screenshotTargetOpt =
          if
            MonoGameDiagnostics.useRenderTargetScreenshots()
            && (serverOpt.IsSome || profilerOpt.IsSome)
          then
            let target =
              match screenshotTarget with
              | ValueSome target -> target
              | ValueNone ->
                let target =
                  new MonoGameDiagnostics.OffscreenScreenshot(
                    this.GraphicsDevice
                  )

                screenshotTarget <- ValueSome target
                target

            target.BeginDraw()
            ValueSome target
          else
            ValueNone

        (match profilerOpt with
         | ValueSome profiler -> profiler.BeginDraw()
         | ValueNone -> ())

        for i = 0 to renderers.Count - 1 do
          renderers[i].Draw(ctx, runner.Frame, drawTime)

        (match profilerOpt with
         | ValueSome profiler -> profiler.EndDraw()
         | ValueNone -> ())

        (match profilerOpt with
         | ValueSome profiler when profiler.Enabled ->
           let metrics = this.GraphicsDevice.Metrics

           profiler.PublishGpuMetrics(
             metrics.DrawCount,
             metrics.PrimitiveCount,
             metrics.TextureCount
           )
         | _ -> ())

        match screenshotTargetOpt with
        | ValueSome target -> target.EndDrawAndBlit()
        | ValueNone -> ()

        let capturePng() =
          match screenshotTargetOpt with
          | ValueSome target -> target.CapturePng()
          | ValueNone ->
            MonoGameDiagnostics.captureScreenshotPng(this.GraphicsDevice)

        let captureToPath(path: string) =
          match screenshotTargetOpt with
          | ValueSome target ->
            let png = target.CapturePng()
            writePngFile path png.Bytes
          | ValueNone ->
            MonoGameDiagnostics.captureScreenshot this.GraphicsDevice path

        let profilerPath =
          match profilerOpt with
          | ValueSome profiler -> profiler.DrainScreenshot()
          | ValueNone -> ValueNone

        match serverOpt with
        | ValueSome server ->
          let count = server.DrainScreenshotWaiters(shotBatch)

          if count > 0 then
            let png = capturePng()

            profilerPath
            |> ValueOption.iter(fun path -> writePngFile path png.Bytes)

            server.CompleteScreenshots(
              shotBatch,
              png.Bytes,
              png.Width,
              png.Height,
              frameCount
            )

            shotBatch.Clear()
          else
            profilerPath |> ValueOption.iter captureToPath
        | ValueNone -> profilerPath |> ValueOption.iter captureToPath

        (match serverOpt with
         | ValueSome server ->
           server.UpdateStats(
             frameCount,
             runner.GameTime.TotalTime,
             paused,
             ctx.WindowWidth,
             ctx.WindowHeight,
             profilerSnapshot()
           )
         | ValueNone -> ())

        match activeStep, serverOpt with
        | ValueSome request, ValueSome server ->
          let shouldQuit = runner.ShouldQuit || serverQuit()

          server.CompleteStep(
            request,
            frameCount,
            stepsExecuted,
            shouldQuit,
            runner.GameTime.TotalTime,
            paused
          )

          activeStep <- ValueNone
          stepReadyForDraw <- false
        | _ -> ()

        if exitAfterDraw || runner.ShouldQuit || serverQuit() then
          exitAfterDraw <- false
          this.Exit()
      | _ -> ()
    with ex ->
      failAgent(string ex)

      match serverOpt with
      | ValueSome server -> server.PublishCrashAndFlush(string ex)
      | ValueNone -> ()

      reraise()

  override _.Dispose(disposing) =
    if disposing then
      failAgent "game_exited"

      match serverOpt with
      | ValueSome server -> server.Dispose()
      | ValueNone -> ()

      serverOpt <- ValueNone

      overlayOpt |> ValueOption.iter(fun overlay -> overlay.Dispose())
      overlayOpt <- ValueNone

      match screenshotTarget with
      | ValueSome target ->
        (target :> IDisposable).Dispose()
        screenshotTarget <- ValueNone
      | ValueNone -> ()

      for i = 0 to renderers.Count - 1 do
        match renderers[i] with
        | :? IDisposable as d -> d.Dispose()
        | _ -> ()

      runnerOpt |> ValueOption.iter(fun runner -> runner.Dispose())

      ctxOpt
      |> ValueOption.iter(fun ctx ->
        match GameContext.tryGetService<IAssets> ctx with
        | ValueSome assets -> assets.Dispose()
        | _ -> ())

      audioServiceOpt |> ValueOption.iter(fun audio -> audio.Dispose())

    base.Dispose(disposing)

  interface IDisposable with
    member this.Dispose() = this.Dispose(true)
