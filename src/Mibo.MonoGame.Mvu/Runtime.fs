namespace Mibo.Elmish

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Audio
open Mibo.Diagnostics
open Mibo.Input
open Mibo.Windowing

// ─────────────────────────────────────────────────────────────────────────────
// MiboGame: the MonoGame-backed Elmish host.
//
// Mirrors RaylibGame's responsibilities, but expressed through the MonoGame
// Game lifecycle (Initialize → LoadContent → Update → Draw) instead of a flat
// Run() loop. Owns no message-processing state of its own — it delegates all of
// that (dispatch queue, execCmd, updateSubs, deferred effects, FixedStep, tick,
// message pump) to the shared ElmishLoop (Mibo.Core). This host is only the
// I/O shell: window/graphics lifecycle, input polling, rendering dispatch, and
// the per-frame time mapping.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// The MonoGame-backed game host. Subclasses <c>Microsoft.Xna.Framework.Game</c>
/// and drives a shared <see cref="T:Mibo.Elmish.ElmishLoop`2"/> from
/// <c>Update</c>/<c>Draw</c>.
/// </summary>
type MiboGame<'Model, 'Msg>(mgProgram: MonoGameProgram<'Model, 'Msg>) as this =
  inherit Game()

  let program = mgProgram.Program

  let graphics =
    new GraphicsDeviceManager(this, GraphicsProfile = GraphicsProfile.HiDef)

  let loop = ElmishLoop.create(ElmishLoop.coreOfProgram program)
  let renderers = ResizeArray<IRenderer<'Model>>()
  let mutable inputServiceOpt: IInput voption = ValueNone
  let mutable ctxOpt: GameContext voption = ValueNone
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
  let mutable simTotalTime = TimeSpan.Zero
  let mutable stepsExecuted = 0
  let mutable drawElapsed = TimeSpan.Zero
  let shotBatch = ResizeArray<ScreenshotWaiter>()

  let startupOpt = AgentStartup.resolve AgentHost.consoleLog program.Agent
  let agentClock = startupOpt.IsSome

  // Only a profiler supplied with withProfiler is measured. LoadContent
  // registers it.
  let profilerOpt = program.Profiler

  // The cumulative GameConfig, resolved once (mirrors RaylibGame applying
  // config before InitWindow).
  let config =
    let resolved =
      List.fold
        (fun c f -> f c)
        GameConfig.defaultConfig
        (List.rev program.Config)

    match startupOpt with
    | ValueSome startup when startup.Hidden -> GameConfig.withHidden resolved
    | _ -> resolved

  // ── Config: apply it in the ctor, before Initialize runs.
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

  // ── Initialize: build renderers (the MG GraphicsDevice exists by now).
  // LoadContent (below) finishes wiring and starts the loop.
  override _.Initialize() =
    for f in List.rev program.Renderers do
      renderers.Add(f())

    base.Initialize()

  // ── LoadContent: build the GameContext, register MonoGame handles + backend
  // services, then start the shared loop (calls program.Init, execCmd, subs).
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
      loop.Init(ctx)

      match startupOpt with
      | ValueSome startup ->
        paused <- startup.Options.StartPaused

        let server =
          new AgentServer(
            {
              Options = startup.Options
              Overlay = overlayOpt
              HasState = program.AgentState.IsSome
              Backend = "monogame"
              Runtime = "mvu"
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
                  drawElapsed <- TimeSpan.Zero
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
    (
      gameTime: Microsoft.Xna.Framework.GameTime,
      elapsed: TimeSpan,
      tickAudio: bool
    ) =
    if agentClock then
      simTotalTime <- simTotalTime + elapsed
      frameCount <- frameCount + 1L

    let totalTime = if agentClock then simTotalTime else gameTime.TotalGameTime

    let loopTime = {
      TotalTime = totalTime
      ElapsedGameTime = elapsed
    }

    inputServiceOpt |> ValueOption.iter(fun svc -> svc.Poll())

    if tickAudio then
      audioServiceOpt
      |> ValueOption.iter(fun audio -> audio.Tick(float32 elapsed.TotalSeconds))

    loop.TickFrame(elapsed, loopTime) |> ignore
    drawElapsed <- elapsed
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

  // ── Update: poll hardware input, then advance the shared loop.
  override this.Update(gameTime: Microsoft.Xna.Framework.GameTime) =
    base.Update gameTime

    try
      (match profilerOpt with
       | ValueSome profiler -> profiler.BeginFrame()
       | ValueNone -> ())

      match ctxOpt with
      | ValueSome ctx ->
        windowService.SyncBackBuffer(this, ctx)

        if activeStep.IsNone then
          drainControls()

        let quitting = loop.ShouldQuit || AgentHost.serverQuit serverOpt

        if activeStep.IsNone || not stepReadyForDraw then
          if not quitting || activeStep.IsSome then
            match activeStep with
            | ValueSome request ->
              let dt = request.Dt
              let mutable remaining = request.Frames

              while remaining > 0
                    && not(loop.ShouldQuit || AgentHost.serverQuit serverOpt) do
                this.RunOneStep(gameTime, dt, false)
                remaining <- remaining - 1

              if stepsExecuted = 0 then
                drawElapsed <- TimeSpan.Zero

              paused <- true
              stepReadyForDraw <- true
            | ValueNone when not paused ->
              this.RunOneStep(gameTime, gameTime.ElapsedGameTime, true)
            | ValueNone -> drawElapsed <- TimeSpan.Zero

            (match profilerOpt with
             | ValueSome profiler -> profiler.EndUpdate()
             | ValueNone -> ())

            if gameTime.IsRunningSlowly then
              (match profilerOpt with
               | ValueSome profiler -> profiler.NoteSlowFrame()
               | ValueNone -> ())
          else
            (match profilerOpt with
             | ValueSome profiler -> profiler.EndUpdate()
             | ValueNone -> ())
        else
          (match profilerOpt with
           | ValueSome profiler -> profiler.EndUpdate()
           | ValueNone -> ())

        if loop.ShouldQuit || AgentHost.serverQuit serverOpt then
          if activeStep.IsSome then
            exitAfterDraw <- true
          else
            this.Exit()
      | ValueNone -> ()
    with ex ->
      failAgent(string ex)

      match serverOpt with
      | ValueSome server -> server.PublishCrashAndFlush(string ex)
      | ValueNone -> ()

      reraise()

  // ── Draw: render in add-order.
  override this.Draw(gameTime: Microsoft.Xna.Framework.GameTime) =
    base.Draw gameTime

    try
      match ctxOpt with
      | ValueSome ctx ->
        let drawTime =
          if agentClock then
            {
              TotalTime = simTotalTime
              ElapsedGameTime = drawElapsed
            }
          else
            {
              TotalTime = gameTime.TotalGameTime
              ElapsedGameTime = gameTime.ElapsedGameTime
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
            renderers[i].Draw(ctx, loop.Model, drawTime)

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
            TotalTime = simTotalTime
            Paused = paused
            Width = ctx.WindowWidth
            Height = ctx.WindowHeight
            Profiler = AgentHost.profilerSnapshot profilerOpt
          }

          AgentHost.fulfillState {
            Server = server
            Serialize = program.AgentState
            State = loop.Model
            Frame = frameCount
          })

        match activeStep, serverOpt with
        | ValueSome request, ValueSome server ->
          let shouldQuit = loop.ShouldQuit || AgentHost.serverQuit serverOpt

          server.CompleteStep(
            {
              Request = request
              Frame = frameCount
              StepsExecuted = stepsExecuted
              ShouldQuit = shouldQuit
              TotalTime = simTotalTime
              Paused = paused
            }
          )

          activeStep <- ValueNone
          stepReadyForDraw <- false
        | _ -> ()

        if
          exitAfterDraw || AgentHost.serverQuit serverOpt || loop.ShouldQuit
        then
          exitAfterDraw <- false
          this.Exit()
      | ValueNone -> ()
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
      loop.DisposeSubs()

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
