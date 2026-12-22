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

  let startupOpt = AgentStartup.resolve AgentHost.consoleLog program.Agent
  let agentClock = startupOpt.IsSome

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

  let failAgent(message: string) =
    AgentHost.failAgent {
      AgentHost.Server = serverOpt
      AgentHost.ActiveStep = activeStep
      AgentHost.ShotBatch = shotBatch
      AgentHost.Message = message
    }

  let mutable agentControls: AgentHost.AgentHostControls voption = ValueNone

  let stopAgent() =
    failAgent "game_exited"
    serverOpt |> ValueOption.iter(fun server -> server.Dispose())
    serverOpt <- ValueNone
    agentControls <- ValueNone

  let drainControls() =
    agentControls |> ValueOption.iter AgentHost.drainControls

  override _.Initialize() =
    for f in List.rev program.Renderers do
      renderers.Add(f())

    base.Initialize()

  override this.LoadContent() =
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
            InputOverlay.createWithScrollScale(
              rawInput,
              startup.Options.MaxPendingInputs,
              120f
            )

          overlayOpt <- ValueSome overlay
          overlay :> IInput
        | ValueNone -> rawInput

      GameContext.register<IInput> inputService ctx
      inputServiceOpt <- ValueSome inputService

    for register in List.rev program.ServiceRegistrations do
      register ctx

    try
      let runner = new AdaptiveHeadless<'Frame>(program, context = ctx)

      runnerOpt <- ValueSome runner

      match startupOpt with
      | ValueSome startup ->
        runner.Initialize()
        paused <- startup.Options.StartPaused

        let server =
          new AgentServer(
            {
              Options = startup.Options
              Overlay = overlayOpt
              HasState = program.AgentState.IsSome
              Backend = "monogame"
              Runtime = "adaptive"
            }
          )

        serverOpt <- ValueSome server

        agentControls <-
          ValueSome {
            AgentHost.ActiveServer = server
            AgentHost.Pause = fun () -> paused <- true
            AgentHost.Resume = fun () -> paused <- false
            AgentHost.BeginStep =
              fun request ->
                if activeStep.IsNone then
                  paused <- true
                  stepsExecuted <- 0
                  lastStepDt <- TimeSpan.Zero
                  activeStep <- ValueSome request
                  true
                else
                  false
          }

        server.StartListening()
      | ValueNone -> ()
    with ex ->
      failAgent(string ex)

      (try
        this.Dispose(true)
       with _ ->
         ())

      reraise()

  member _.RunOneStep
    (runner: AdaptiveHeadless<'Frame>, elapsed: TimeSpan, tickAudio: bool)
    =
    inputServiceOpt |> ValueOption.iter(fun svc -> svc.Poll())

    if tickAudio then
      audioServiceOpt
      |> ValueOption.iter(fun audio -> audio.Tick(float32 elapsed.TotalSeconds))

    runner.Step(elapsed) |> ignore

    if agentClock then
      frameCount <- frameCount + 1L

    lastStepDt <- elapsed
    stepsExecuted <- stepsExecuted + 1

  member this.CapturePng
    (target: MonoGameDiagnostics.OffscreenScreenshot voption)
    =
    match target with
    | ValueSome target -> target.CapturePng()
    | ValueNone -> MonoGameDiagnostics.captureScreenshotPng(this.GraphicsDevice)

  member this.CaptureToPath
    (target: MonoGameDiagnostics.OffscreenScreenshot voption, path: string)
    =
    match target with
    | ValueSome target ->
      match target.CapturePng() with
      | Ok png -> AgentHost.writePngFile(path, png.Bytes)
      | Error error ->
        AgentHost.consoleLog
          AgentLogLevel.Warning
          $"Offscreen screenshot capture failed, falling back to back buffer: {ScreenshotError.message error}"

        MonoGameDiagnostics.captureScreenshot this.GraphicsDevice path
    | ValueNone ->
      MonoGameDiagnostics.captureScreenshot this.GraphicsDevice path

  override this.Update(gameTime: Microsoft.Xna.Framework.GameTime) =
    base.Update gameTime

    try
      match struct (ctxOpt, runnerOpt) with
      | ValueSome ctx, ValueSome runner ->
        windowService.SyncBackBuffer(this, ctx)

        if activeStep.IsNone then
          drainControls()

        let quitting = runner.ShouldQuit || AgentHost.serverQuit serverOpt

        if activeStep.IsNone || not stepReadyForDraw then
          if not quitting || activeStep.IsSome then
            match activeStep with
            | ValueSome request ->
              let dt = request.Dt
              let mutable remaining = request.Frames

              while remaining > 0
                    && not(runner.ShouldQuit || AgentHost.serverQuit serverOpt) do
                this.RunOneStep(runner, dt, false)
                remaining <- remaining - 1

              paused <- true
              stepReadyForDraw <- true
            | ValueNone when not paused ->
              this.RunOneStep(runner, gameTime.ElapsedGameTime, true)
            | ValueNone -> lastStepDt <- TimeSpan.Zero

        if runner.ShouldQuit || AgentHost.serverQuit serverOpt then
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

  override this.Draw(gameTime: Microsoft.Xna.Framework.GameTime) =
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

        let profilerPath =
          profilerOpt
          |> ValueOption.bind(fun profiler -> profiler.DrainScreenshot())

        match serverOpt with
        | ValueSome server -> server.DrainScreenshotWaiters(shotBatch) |> ignore
        | ValueNone -> ()

        let screenshotTargetOpt =
          if
            MonoGameDiagnostics.useRenderTargetScreenshots()
            && (shotBatch.Count > 0 || profilerPath.IsSome)
          then
            let target =
              match screenshotTarget with
              | ValueSome target -> target
              | ValueNone ->
                let target =
                  MonoGameDiagnostics.OffscreenScreenshot.create(
                    this.GraphicsDevice
                  )

                screenshotTarget <- ValueSome target
                target

            match target.BeginDraw() with
            | Ok() -> ValueSome target
            | Error error ->
              AgentHost.consoleLog
                AgentLogLevel.Warning
                $"Offscreen screenshot begin failed, falling back to back buffer: {ScreenshotError.message error}"

              ValueNone
          else
            ValueNone

        let mutable drawCompleted = false

        try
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

          drawCompleted <- true
        finally
          match screenshotTargetOpt with
          | ValueSome target ->
            if drawCompleted then
              target.EndDrawAndBlit()
            else
              target.RestoreTarget()
          | ValueNone -> ()

        match serverOpt with
        | ValueSome server ->
          if shotBatch.Count > 0 then
            match this.CapturePng(screenshotTargetOpt) with
            | Ok png ->
              profilerPath
              |> ValueOption.iter(fun path ->
                AgentHost.writePngFile(path, png.Bytes))

              server.CompleteScreenshots(
                {
                  Waiters = shotBatch
                  Png = png.Bytes
                  Width = png.Width
                  Height = png.Height
                  Frame = frameCount
                }
              )

              shotBatch.Clear()
            | Error error ->
              server.FailScreenshots(shotBatch, ScreenshotError.message error)
              shotBatch.Clear()
          else
            profilerPath
            |> ValueOption.iter(fun path ->
              this.CaptureToPath(screenshotTargetOpt, path))
        | ValueNone ->
          profilerPath
          |> ValueOption.iter(fun path ->
            this.CaptureToPath(screenshotTargetOpt, path))

        serverOpt
        |> ValueOption.iter(fun server ->
          server.UpdateStats {
            Frame = frameCount
            TotalTime = runner.GameTime.TotalTime
            Paused = paused
            Width = ctx.WindowWidth
            Height = ctx.WindowHeight
            Profiler = AgentHost.profilerSnapshot profilerOpt
          }

          AgentHost.fulfillState {
            Server = server
            Serialize = program.AgentState
            State = runner.Frame
            Frame = frameCount
          })

        match activeStep, serverOpt with
        | ValueSome request, ValueSome server ->
          let shouldQuit = runner.ShouldQuit || AgentHost.serverQuit serverOpt

          server.CompleteStep(
            {
              Request = request
              Frame = frameCount
              StepsExecuted = stepsExecuted
              ShouldQuit = shouldQuit
              TotalTime = runner.GameTime.TotalTime
              Paused = paused
            }
          )

          activeStep <- ValueNone
          stepReadyForDraw <- false
        | _ -> ()

        if
          exitAfterDraw || runner.ShouldQuit || AgentHost.serverQuit serverOpt
        then
          exitAfterDraw <- false
          this.Exit()
      | _ -> ()
    with ex ->
      failAgent(string ex)

      match serverOpt with
      | ValueSome server -> server.PublishCrashAndFlush(string ex)
      | ValueNone -> ()

      reraise()

  override _.OnExiting(sender, args) =
    stopAgent()
    base.OnExiting(sender, args)

  override _.Dispose(disposing) =
    if disposing then
      stopAgent()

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

      renderers.Clear()
      runnerOpt |> ValueOption.iter(fun runner -> runner.Dispose())
      runnerOpt <- ValueNone

      ctxOpt
      |> ValueOption.iter(fun ctx ->
        match GameContext.tryGetService<IAssets> ctx with
        | ValueSome assets -> assets.Dispose()
        | _ -> ())

      ctxOpt <- ValueNone

      audioServiceOpt |> ValueOption.iter(fun audio -> audio.Dispose())

      audioServiceOpt <- ValueNone

    base.Dispose(disposing)

  interface IDisposable with
    member this.Dispose() = this.Dispose(true)
