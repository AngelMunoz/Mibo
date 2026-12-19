namespace Mibo.Elmish

open System
open System.Collections.Generic
open System.IO
open Raylib_cs
open Mibo.Audio
open Mibo.Diagnostics
open Mibo.Input
open Mibo.Windowing

/// <summary>
/// The raylib-backed game host. Owns the window/audio lifecycle and delegates
/// message processing to a shared <see cref="T:Mibo.Elmish.ElmishLoop`2"/>.
/// </summary>
type RaylibGame<'Model, 'Msg>(program: Program<'Model, 'Msg>) =
  let loop = ElmishLoop.create(ElmishLoop.coreOfProgram program)
  let renderers = ResizeArray<IRenderer<'Model>>()
  let mutable inputServiceOpt: IInput voption = ValueNone

  member _.Run() =
    let startupOpt = AgentStartup.resolve program.Agent

    let config =
      let resolved =
        List.fold
          (fun c f -> f c)
          GameConfig.defaultConfig
          (List.rev program.Config)

      match startupOpt with
      | ValueSome startup when startup.Hidden -> GameConfig.withHidden resolved
      | _ -> resolved

    // Window flags are pre-init only (raylib ignores SetConfigFlags once the
    // window exists), so ApplyConfig runs before InitWindow.
    RaylibWindow.ApplyConfig(config)
    Raylib.InitWindow(config.Width, config.Height, config.Title)
    Raylib.SetExitKey(KeyboardKey.Null)
    Raylib.InitAudioDevice()

    config.TargetFPS |> ValueOption.iter Raylib.SetTargetFPS

    match config.MinWidth, config.MinHeight with
    | ValueSome w, ValueSome h -> Raylib.SetWindowMinSize(w, h)
    | ValueSome w, ValueNone -> Raylib.SetWindowMinSize(w, config.Height)
    | ValueNone, ValueSome h -> Raylib.SetWindowMinSize(config.Width, h)
    | ValueNone, ValueNone -> ()

    // Reverse to match add-order (the list is ::-prepended, like Config).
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

    let mutable serverOpt: AgentServer voption = ValueNone

    try
      // Initialize the shared loop (calls program.Init, execCmd, updateSubs).
      loop.Init(ctx)

      match startupOpt with
      | ValueSome startup ->
        let server =
          new AgentServer(
            {
              Options = startup.Options
              Overlay = overlayOpt
              Backend = "raylib"
              Runtime = "mvu"
            }
          )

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

      loop.DisposeSubs()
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
    let mutable simTotalTime = TimeSpan.Zero
    let shotBatch = ResizeArray<ScreenshotWaiter>()

    let serverQuit() =
      serverOpt |> ValueOption.exists(fun server -> server.QuitRequested)

    let writePngFile(path: string, png: byte[]) =
      match Path.GetDirectoryName path with
      | null
      | "" -> ()
      | dir -> Directory.CreateDirectory(dir) |> ignore

      File.WriteAllBytes(path, png)

    let profilerSnapshot() =
      profilerOpt |> ValueOption.map(fun profiler -> profiler.Snapshot)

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
              activeStep <- ValueSome request
              keepDraining <- false
            else
              server.FailStep(request, "step_in_progress")
          | ValueNone -> keepDraining <- false
      | ValueNone -> ()

    try
      try
        while not(
          loop.ShouldQuit || RaylibHelpers.windowShouldClose() || serverQuit()
        ) do
          drainControls()
          let quitting = loop.ShouldQuit || serverQuit()

          if not quitting || activeStep.IsSome then
            (match profilerOpt with
             | ValueSome profiler -> profiler.BeginFrame()
             | ValueNone -> ())

            let dt = TimeSpan.FromSeconds(float(Raylib.GetFrameTime()))
            let mutable drawElapsed = TimeSpan.Zero
            let mutable stepsExecuted = 0

            if Raylib.IsWindowResized().AsBool() then
              ctx.UpdateDimensions(
                Raylib.GetScreenWidth(),
                Raylib.GetScreenHeight()
              )

            let runOneStep(elapsed: TimeSpan, tickAudio: bool) =
              if agentClock then
                simTotalTime <- simTotalTime + elapsed
                frameCount <- frameCount + 1L

              let totalTime =
                if agentClock then
                  simTotalTime
                else
                  TimeSpan.FromSeconds(Raylib.GetTime())

              let gameTime = {
                TotalTime = totalTime
                ElapsedGameTime = elapsed
              }

              inputServiceOpt |> ValueOption.iter(fun svc -> svc.Poll())

              if tickAudio then
                audio.Tick(float32 elapsed.TotalSeconds)

              loop.TickFrame(elapsed, gameTime) |> ignore
              drawElapsed <- elapsed
              stepsExecuted <- stepsExecuted + 1

            match activeStep with
            | ValueSome request ->
              let mutable remaining = request.Frames

              while remaining > 0 && not(loop.ShouldQuit || serverQuit()) do
                runOneStep(request.Dt, false)
                remaining <- remaining - 1

              if stepsExecuted = 0 then
                drawElapsed <- TimeSpan.Zero

              paused <- true
            | ValueNone when not paused -> runOneStep(dt, true)
            | ValueNone -> ()

            (match profilerOpt with
             | ValueSome profiler -> profiler.EndUpdate()
             | ValueNone -> ())

            let drawTotal =
              if agentClock then
                simTotalTime
              else
                TimeSpan.FromSeconds(Raylib.GetTime())

            let drawTime = {
              TotalTime = drawTotal
              ElapsedGameTime = drawElapsed
            }

            Raylib.BeginDrawing()
            Raylib.ClearBackground(Color.Black)

            (match profilerOpt with
             | ValueSome profiler -> profiler.BeginDraw()
             | ValueNone -> ())

            for i = 0 to renderers.Count - 1 do
              renderers[i].Draw(ctx, loop.Model, drawTime)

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
                  |> ValueOption.iter(fun path -> writePngFile(path, png.Bytes))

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

            (match serverOpt with
             | ValueSome server ->
               server.UpdateStats(
                 {
                   Frame = frameCount
                   TotalTime = simTotalTime
                   Paused = paused
                   Width = ctx.WindowWidth
                   Height = ctx.WindowHeight
                   Profiler = profilerSnapshot()
                 }
               )
             | ValueNone -> ())

            match activeStep, serverOpt with
            | ValueSome request, ValueSome server ->
              let shouldQuit = loop.ShouldQuit || serverQuit()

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

      loop.DisposeSubs()
      (GameContext.getService<IAssets> ctx).Dispose()
      audio.Dispose()
      Raylib.CloseAudioDevice()
      Raylib.CloseWindow()
