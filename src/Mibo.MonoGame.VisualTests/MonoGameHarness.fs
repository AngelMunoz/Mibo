namespace Mibo.MonoGame.VisualTests

open System
open System.Threading.Tasks
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics3D
open Mibo.VisualTests

/// <summary>
/// Main-thread-owned MonoGame context: the game, device, shared primitives,
/// and a frame counter that only the main thread touches.
/// </summary>
type MonoGameGpuContext
  internal
  (
    game: Game,
    manager: GraphicsDeviceManager,
    device: GraphicsDevice,
    primitives: Primitive3D.PrimitiveSet,
    postProcessBatch: SpriteBatch,
    width: int,
    height: int
  ) =
  /// <summary>The headless test game (never runs a loop).</summary>
  member _.Game = game

  /// <summary>The device manager that created the device.</summary>
  member _.Manager = manager

  /// <summary>The graphics device.</summary>
  member _.Device = device

  /// <summary>Shared unit primitives, uploaded once at init.</summary>
  member _.Primitives = primitives

  /// <summary>
  /// Shared sprite batch for post-process composite actions.
  /// </summary>
  member _.PostProcessBatch = postProcessBatch

  /// <summary>Backbuffer width in pixels.</summary>
  member _.Width = width

  /// <summary>Backbuffer height in pixels.</summary>
  member _.Height = height

  /// <summary>Frames rendered so far (drives GameTime).</summary>
  member val FrameIndex = 0 with get, set

/// <summary>
/// Headless MonoGame harness: one hidden 256x256 device owned by the OS main
/// thread, following the MonoGame test-fixture pattern (create a
/// <c>Game</c>, set the device manager, call <c>CreateDevice</c> — no
/// <c>Run</c> loop needed). The SDL window stays hidden without hacks.
/// </summary>
/// <remarks>
/// Tests render straight onto the backbuffer instead of an outer render
/// target: both the 2D renderer and the 3D pipeline call
/// <c>SetRenderTarget(null)</c> during shadow/post-process passes.
/// </remarks>
module MonoGameHarness =

  /// <summary>Canonical hidden backbuffer width.</summary>
  let canvasWidth = 256

  /// <summary>Canonical hidden backbuffer height.</summary>
  let canvasHeight = 256

  /// <summary>Artifact directory name for this backend.</summary>
  let backendName = VisualAssert.backendMonoGame

  let private gameTimeFor(frameIndex: int) : Mibo.Elmish.GameTime = {
    TotalTime = TimeSpan.FromSeconds(float frameIndex / 60.0)
    ElapsedGameTime = TimeSpan.FromSeconds(1.0 / 60.0)
  }

  /// <summary>Creates the game and device. Runs on the OS main thread.</summary>
  let init() : MonoGameGpuContext =
    let game = new Game()
    let gdm = new GraphicsDeviceManager(game)
    gdm.PreferredBackBufferWidth <- canvasWidth
    gdm.PreferredBackBufferHeight <- canvasHeight
    gdm.PreferredDepthStencilFormat <- DepthFormat.Depth24Stencil8
    gdm.GraphicsProfile <- GraphicsProfile.HiDef

    let manager =
      game.Services.GetService(typeof<IGraphicsDeviceManager>)
      :?> IGraphicsDeviceManager

    manager.CreateDevice()
    let device = game.GraphicsDevice
    let presentation = device.PresentationParameters

    if
      presentation.BackBufferWidth <> canvasWidth
      || presentation.BackBufferHeight <> canvasHeight
    then
      failwithf
        "Backbuffer is %dx%d but the harness needs %dx%d."
        presentation.BackBufferWidth
        presentation.BackBufferHeight
        canvasWidth
        canvasHeight

    let primitives = Primitive3D.create(device)
    let batch = new SpriteBatch(device)

    MonoGameGpuContext(
      game,
      gdm,
      device,
      primitives,
      batch,
      canvasWidth,
      canvasHeight
    )

  // NOTE: Game.Dispose() is deliberately not called here. It never
  // returns on this harness, even on the OS main thread (verified: all 5
  // tests pass, then cleanup blocks inside Game.Dispose). In the
  // MonoGame source, Game.Dispose disposes the graphics device manager
  // (MonoGame.Framework/Game.cs:133-135) and then runs the SDL platform
  // teardown (Game.cs:139-145 -> Platform/SDL/SDLGamePlatform.cs:344-354),
  // which destroys the window and calls Sdl.Quit() for a game whose Run
  // loop never started; that teardown blocks. The manager teardown below
  // already frees the graphics device and every graphics resource; the OS
  // reclaims the hidden window and SDL state when this single-shot test
  // process exits.
  /// <summary>
  /// Frees batch, primitives, and the graphics device through the manager.
  /// Runs on the OS main thread. See the note above for why
  /// <c>Game.Dispose()</c> is not called.
  /// </summary>
  let cleanup(gpu: MonoGameGpuContext) : unit =
    gpu.PostProcessBatch.Dispose()
    gpu.Primitives.Cube.Dispose()
    gpu.Primitives.Sphere.Dispose()
    gpu.Primitives.Cylinder.Dispose()
    gpu.Primitives.Plane.Dispose()
    gpu.Primitives.Torus.Dispose()
    gpu.Primitives.Cone.Dispose()
    gpu.Manager.Dispose()

  /// <summary>
  /// Enqueues <paramref name="work"/> for the OS main thread and returns a
  /// task for its result. Use it for renderer creation/disposal so GL calls
  /// stay on the main thread.
  /// </summary>
  let runAsync
    (dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>)
    (work: MonoGameGpuContext -> 'T)
    : Task<'T> =
    dispatcher.Enqueue work

  let private resetState
    (device: GraphicsDevice)
    (width: int)
    (height: int)
    : unit =
    device.SetRenderTarget(null)
    device.Viewport <- Viewport(0, 0, width, height)
    device.BlendState <- BlendState.Opaque
    device.DepthStencilState <- DepthStencilState.Default
    device.RasterizerState <- RasterizerState.CullCounterClockwise

  let private readBack
    (device: GraphicsDevice)
    (width: int)
    (height: int)
    : CapturedFrame =
    let data = Array.zeroCreate<Color>(width * height)
    device.GetBackBufferData(data)

    // GetBackBufferData already hands back top-down rows on every backend:
    // the OpenGL implementation flips GL.ReadPixels' bottom-up rows
    // internally (see PlatformGetBackBufferData). Do NOT flip again here.
    let bytes = Array.zeroCreate<byte>(width * height * 4)

    for i = 0 to data.Length - 1 do
      bytes[i * 4] <- data[i].R
      bytes[i * 4 + 1] <- data[i].G
      bytes[i * 4 + 2] <- data[i].B
      bytes[i * 4 + 3] <- data[i].A

    {
      Width = width
      Height = height
      Rgba = bytes
    }

  /// <summary>
  /// Renders one frame onto the backbuffer on the main thread: resets
  /// target/viewport/state, registers the game handles, runs
  /// <paramref name="draw"/>, restores the backbuffer, and reads it back as a
  /// top-down RGBA capture.
  /// </summary>
  let renderFrameAsync
    (dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>)
    (draw: GameContext -> Mibo.Elmish.GameTime -> unit)
    : Task<CapturedFrame> =
    runAsync dispatcher (fun gpu ->
      let device = gpu.Device
      resetState device gpu.Width gpu.Height
      let ctx = GameContext.create(gpu.Width, gpu.Height)
      MonoGameGameContext.register gpu.Game ctx
      gpu.FrameIndex <- gpu.FrameIndex + 1
      let time = gameTimeFor gpu.FrameIndex

      try
        draw ctx time
      finally
        device.SetRenderTarget(null)

      readBack device gpu.Width gpu.Height)

  /// <summary>
  /// Runs <paramref name="warmupFrames"/> warmup frames, then measures bytes
  /// allocated on the main thread across <paramref name="measuredFrames"/>
  /// frames of <paramref name="draw"/>. The <c>GameContext</c> is created
  /// once outside the frame loop so the result measures only renderer work.
  /// </summary>
  let measureAllocationsAsync
    (dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>)
    (warmupFrames: int)
    (measuredFrames: int)
    (draw: GameContext -> Mibo.Elmish.GameTime -> unit)
    : Task<AllocMeasurement> =
    runAsync dispatcher (fun gpu ->
      let device = gpu.Device
      let ctx = GameContext.create(gpu.Width, gpu.Height)
      MonoGameGameContext.register gpu.Game ctx

      let drawOne() =
        resetState device gpu.Width gpu.Height
        gpu.FrameIndex <- gpu.FrameIndex + 1
        let time = gameTimeFor gpu.FrameIndex

        try
          draw ctx time
        finally
          device.SetRenderTarget(null)

      for _ = 1 to warmupFrames do
        drawOne()

      let before = GC.GetAllocatedBytesForCurrentThread()

      for _ = 1 to measuredFrames do
        drawOne()

      let total = GC.GetAllocatedBytesForCurrentThread() - before
      AllocMeasurement.create warmupFrames measuredFrames total)
