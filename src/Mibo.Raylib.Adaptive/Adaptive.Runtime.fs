namespace Mibo.Adaptive

open System
open System.IO
open Raylib_cs
open Mibo.Audio
open Mibo.Input
open Mibo.Elmish
open Mibo.Diagnostics
open Mibo.Windowing

// ─────────────────────────────────────────────────────────────────────────────
// AdaptiveRaylibGame: the raylib-backed host for adaptive programs.
//
// Mirrors RaylibGame's responsibilities (window/audio lifecycle, input polling,
// render dispatch) but delegates the per-frame simulation to an
// AdaptiveHeadless runner instead of the Elmish message-processing loop. The
// host is only the I/O shell: it owns no simulation state of its own.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// The raylib-backed host for adaptive programs. Owns the window/audio
/// lifecycle like <see cref="T:Mibo.Elmish.RaylibGame`2"/> and delegates the
/// per-frame simulation to an <see cref="T:Mibo.Adaptive.AdaptiveHeadless`1"/>
/// runner.
/// </summary>
type AdaptiveRaylibGame<'Frame>(program: AdaptiveProgram<'Frame>) =

  /// <summary>Run the host: open the window, drive the frame loop, then tear down.</summary>
  member _.Run() =
    let startupOpt = AgentStartup.resolve AgentHost.consoleLog program.Agent

    let config =
      let resolved =
        List.fold
          (fun c f -> f c)
          GameConfig.defaultConfig
          (List.rev program.Config)

      match startupOpt with
      | ValueSome startup when startup.Hidden -> GameConfig.withHidden resolved
      | _ -> resolved

    RaylibWindow.ApplyConfig(config)
    Raylib.InitWindow(config.Width, config.Height, config.Title)
    Raylib.SetExitKey(KeyboardKey.Null)
    Raylib.InitAudioDevice()

    config.TargetFPS |> ValueOption.defaultValue 60 |> Raylib.SetTargetFPS

    match config.MinWidth, config.MinHeight with
    | ValueSome w, ValueSome h -> Raylib.SetWindowMinSize(w, h)
    | ValueSome w, ValueNone -> Raylib.SetWindowMinSize(w, config.Height)
    | ValueNone, ValueSome h -> Raylib.SetWindowMinSize(config.Width, h)
    | ValueNone, ValueNone -> ()

    let renderers = ResizeArray<IRenderer<'Frame>>()

    for f in List.rev program.Renderers do
      renderers.Add(f())

    let ctx = GameContext.create(config.Width, config.Height)

    let assets =
      match program.AssetsBasePath with
      | ValueSome p -> AssetsService.createWithBasePath(p)
      | ValueNone -> AssetsService.create()

    GameContext.register<IAssets> assets ctx
    GameContext.register<IWindow> (RaylibWindow(config.WindowMode)) ctx

    let audio = new AudioService(program.AssetsBasePath)
    GameContext.register<IAudio> audio ctx
    GameContext.register<AudioService> audio ctx

    let profilerOpt = program.Profiler

    profilerOpt
    |> ValueOption.iter(fun profiler ->
      GameContext.register<FrameProfiler> profiler ctx)

    let mutable overlayOpt: InputOverlay voption = ValueNone
    let mutable inputServiceOpt: IInput voption = ValueNone

    if program.HasInput then
      let rawInput = Input.create []

      let inputService =
        match startupOpt with
        | ValueSome startup ->
          let overlay =
            InputOverlay.create(rawInput, startup.Options.MaxPendingInputs)

          overlayOpt <- ValueSome overlay
          overlay :> IInput
        | ValueNone -> rawInput

      GameContext.register<IInput> inputService ctx
      inputServiceOpt <- ValueSome inputService

    for register in List.rev program.ServiceRegistrations do
      register ctx

    let runner = new AdaptiveHeadless<'Frame>(program, context = ctx)
    let mutable serverOpt: AgentServer voption = ValueNone

    try
      match startupOpt with
      | ValueSome _ -> runner.Initialize()
      | ValueNone -> ()

      match startupOpt with
      | ValueSome startup ->
        let server =
          new AgentServer {
            Options = startup.Options
            Overlay = overlayOpt
            HasState = program.AgentState.IsSome
            Backend = "raylib"
            Runtime = "adaptive"
          }

        serverOpt <- ValueSome server
        server.StartListening()
      | ValueNone -> ()
    with ex ->
      match serverOpt with
      | ValueSome server ->
        (server :> IDisposable).Dispose()
        serverOpt <- ValueNone
      | ValueNone -> ()

      overlayOpt |> ValueOption.iter(fun overlay -> overlay.Dispose())

      for i = 0 to renderers.Count - 1 do
        match renderers[i] with
        | :? IDisposable as d -> d.Dispose()
        | _ -> ()

      runner.Dispose()
      assets.Dispose()
      audio.Dispose()
      Raylib.CloseAudioDevice()
      Raylib.CloseWindow()
      reraise()

    let agentClock = startupOpt.IsSome

    let mutable paused =
      match startupOpt with
      | ValueSome startup -> startup.Options.StartPaused
      | ValueNone -> false

    let mutable activeStep: StepRequest voption = ValueNone
    let mutable frameCount = 0L
    let shotBatch = ResizeArray<ScreenshotWaiter>()

    let agentControls: AgentHost.AgentHostControls voption =
      serverOpt
      |> ValueOption.map(fun server -> {
        AgentHost.ActiveServer = server
        AgentHost.Pause = fun () -> paused <- true
        AgentHost.Resume = fun () -> paused <- false
        AgentHost.BeginStep =
          fun request ->
            if activeStep.IsNone then
              paused <- true
              activeStep <- ValueSome request
              true
            else
              false
      })

    let drainControls() =
      agentControls |> ValueOption.iter AgentHost.drainControls

    let mutable stepsExecuted = 0
    let mutable lastStepDt = TimeSpan.Zero

    let runOneStep(elapsed: TimeSpan, tickAudio: bool) =
      inputServiceOpt |> ValueOption.iter(fun svc -> svc.Poll())

      if tickAudio then
        audio.Tick(float32 elapsed.TotalSeconds)

      runner.Step(elapsed) |> ignore

      if agentClock then
        frameCount <- frameCount + 1L

      lastStepDt <- elapsed
      stepsExecuted <- stepsExecuted + 1

    try
      try
        while not(
          runner.ShouldQuit
          || RaylibHelpers.windowShouldClose()
          || AgentHost.serverQuit serverOpt
        ) do
          drainControls()
          let quitting = runner.ShouldQuit || AgentHost.serverQuit serverOpt

          if not quitting || activeStep.IsSome then
            let dt = TimeSpan.FromSeconds(float(Raylib.GetFrameTime()))
            stepsExecuted <- 0
            lastStepDt <- TimeSpan.Zero

            if Raylib.IsWindowResized().AsBool() then
              ctx.UpdateDimensions(
                Raylib.GetScreenWidth(),
                Raylib.GetScreenHeight()
              )

            match activeStep with
            | ValueSome request ->
              let mutable remaining = request.Frames

              while remaining > 0
                    && not(runner.ShouldQuit || AgentHost.serverQuit serverOpt) do
                runOneStep(request.Dt, false)
                remaining <- remaining - 1

              paused <- true
            | ValueNone when not paused -> runOneStep(dt, true)
            | ValueNone -> lastStepDt <- TimeSpan.Zero

            let drawElapsed =
              if paused then
                if stepsExecuted > 0 then lastStepDt else TimeSpan.Zero
              else
                runner.GameTime.ElapsedGameTime

            let drawTime = {
              runner.GameTime with
                  ElapsedGameTime = drawElapsed
            }

            Raylib.BeginDrawing()
            Raylib.ClearBackground(Color.Black)

            (match profilerOpt with
             | ValueSome profiler -> profiler.BeginDraw()
             | ValueNone -> ())

            for i = 0 to renderers.Count - 1 do
              renderers[i].Draw(ctx, runner.Frame, drawTime)

            (match profilerOpt with
             | ValueSome profiler -> profiler.EndDraw()
             | ValueNone -> ())

            let profilerPath =
              match profilerOpt with
              | ValueSome profiler -> profiler.DrainScreenshot()
              | ValueNone -> ValueNone

            match serverOpt with
            | ValueSome server ->
              let count = server.DrainScreenshotWaiters(shotBatch)

              if count > 0 then
                match RaylibDiagnostics.captureScreenshotPng() with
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
                  server.FailScreenshots(
                    shotBatch,
                    ScreenshotError.message error
                  )

                  shotBatch.Clear()
              else
                profilerPath
                |> ValueOption.iter(RaylibDiagnostics.captureScreenshot)
            | ValueNone ->
              profilerPath
              |> ValueOption.iter(RaylibDiagnostics.captureScreenshot)

            Raylib.EndDrawing()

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
              let shouldQuit =
                runner.ShouldQuit || AgentHost.serverQuit serverOpt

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
            | _ -> ()
      with ex ->
        match serverOpt with
        | ValueSome server ->
          activeStep
          |> ValueOption.iter(fun request ->
            server.FailStep(request, string ex))

          if shotBatch.Count > 0 then
            server.FailScreenshots(shotBatch, string ex)
            shotBatch.Clear()

          server.PublishCrashAndFlush(string ex)
        | ValueNone -> ()

        reraise()
    finally
      match serverOpt with
      | ValueSome server ->
        activeStep
        |> ValueOption.iter(fun request ->
          server.FailStep(request, "game_exited"))

        if shotBatch.Count > 0 then
          server.FailScreenshots(shotBatch, "game_exited")
          shotBatch.Clear()

        server.Dispose()
      | ValueNone -> ()

      overlayOpt |> ValueOption.iter(fun overlay -> overlay.Dispose())

      for i = 0 to renderers.Count - 1 do
        match renderers[i] with
        | :? IDisposable as d -> d.Dispose()
        | _ -> ()

      runner.Dispose()
      assets.Dispose()
      audio.Dispose()
      Raylib.CloseAudioDevice()
      Raylib.CloseWindow()
