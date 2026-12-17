#nowarn "9"

namespace Mibo.Raylib.VisualTests

open System
open System.Runtime.InteropServices
open System.Threading.Tasks
open FSharp.NativeInterop
open Raylib_cs
open Mibo.Elmish
open Mibo.VisualTests

/// <summary>
/// Main-thread-owned raylib context: canvas size plus a frame counter that
/// only the main thread touches.
/// </summary>
type RaylibGpuContext internal (width: int, height: int) =
  /// <summary>Backbuffer width in pixels.</summary>
  member _.Width = width

  /// <summary>Backbuffer height in pixels.</summary>
  member _.Height = height

  /// <summary>Frames rendered so far (drives GameTime).</summary>
  member val FrameIndex = 0 with get, set

/// <summary>
/// Headless raylib harness: one hidden 256x256 window owned by the OS main
/// thread. Tests render through <c>renderFrameAsync</c> and measure
/// steady-state allocations through <c>measureAllocationsAsync</c>.
/// </summary>
/// <remarks>
/// Tests render onto the hidden window's fixed-size backbuffer instead of an
/// outer <c>RenderTexture2D</c>: both the 2D post-process drain
/// (<c>EndTextureMode</c>) and the 3D pipeline shadow/post passes rebind the
/// backbuffer (raylib has no FBO stack).
/// </remarks>
module RaylibHarness =

  /// <summary>Canonical hidden backbuffer width.</summary>
  let canvasWidth = 256

  /// <summary>Canonical hidden backbuffer height.</summary>
  let canvasHeight = 256

  /// <summary>Artifact directory name for this backend.</summary>
  let backendName = VisualAssert.backendRaylib

  let private gameTimeFor(frameIndex: int) : GameTime = {
    TotalTime = TimeSpan.FromSeconds(float frameIndex / 60.0)
    ElapsedGameTime = TimeSpan.FromSeconds(1.0 / 60.0)
  }

  /// <summary>Creates the hidden window. Runs on the OS main thread.</summary>
  let init() : RaylibGpuContext =
    Raylib.SetTraceLogLevel(TraceLogLevel.Warning)
    Raylib.SetConfigFlags(ConfigFlags.HiddenWindow)
    Raylib.InitWindow(canvasWidth, canvasHeight, "Mibo.Raylib.VisualTests")
    let width = Raylib.GetRenderWidth()
    let height = Raylib.GetRenderHeight()

    if width <> canvasWidth || height <> canvasHeight then
      failwithf
        "Render size is %dx%d but the harness needs %dx%d (check HiDPI flags)."
        width
        height
        canvasWidth
        canvasHeight

    RaylibGpuContext(width, height)

  /// <summary>Closes the hidden window. Runs on the OS main thread.</summary>
  let cleanup(_ctx: RaylibGpuContext) : unit = Raylib.CloseWindow()

  /// <summary>
  /// Enqueues <paramref name="work"/> for the OS main thread and returns a
  /// task for its result. Use it for renderer creation/disposal so GL calls
  /// stay on the main thread.
  /// </summary>
  let runAsync
    (dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>)
    (work: RaylibGpuContext -> 'T)
    : Task<'T> =
    dispatcher.Enqueue work

  let private readPixels (width: int) (height: int) : CapturedFrame =
    let pixels = Rlgl.ReadScreenPixels(width, height)

    if NativePtr.toNativeInt pixels = 0n then
      failwith "rlReadScreenPixels returned NULL."

    try
      let bytes = Array.zeroCreate<byte>(width * height * 4)
      Marshal.Copy(NativePtr.toNativeInt pixels, bytes, 0, bytes.Length)

      {
        Width = width
        Height = height
        Rgba = bytes
      }
    finally
      Raylib.MemFree(NativePtr.toVoidPtr pixels)

  /// <summary>
  /// Renders one frame on the main thread: begins drawing, runs
  /// <paramref name="draw"/>, flushes pending rlgl geometry, reads pixels
  /// before <c>EndDrawing</c>, and ends drawing so buffers reset cleanly for
  /// the next test. Returns a top-down RGBA capture (rlgl already hands back
  /// top-down rows).
  /// </summary>
  let renderFrameAsync
    (dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>)
    (draw: GameContext -> GameTime -> unit)
    : Task<CapturedFrame> =
    runAsync dispatcher (fun gpu ->
      let ctx = GameContext.create(gpu.Width, gpu.Height)
      gpu.FrameIndex <- gpu.FrameIndex + 1
      let time = gameTimeFor gpu.FrameIndex
      Raylib.BeginDrawing()

      try
        try
          draw ctx time
        finally
          Rlgl.DrawRenderBatchActive()

        readPixels gpu.Width gpu.Height
      finally
        Raylib.EndDrawing())

  /// <summary>
  /// Runs <paramref name="warmupFrames"/> warmup frames, then measures bytes
  /// allocated on the main thread across <paramref name="measuredFrames"/>
  /// frames of <paramref name="draw"/>. The <c>GameContext</c> is created
  /// once outside the frame loop so the result measures only renderer work.
  /// </summary>
  let measureAllocationsAsync
    (dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>)
    (warmupFrames: int)
    (measuredFrames: int)
    (draw: GameContext -> GameTime -> unit)
    : Task<AllocMeasurement> =
    runAsync dispatcher (fun gpu ->
      let ctx = GameContext.create(gpu.Width, gpu.Height)

      let drawOne() =
        gpu.FrameIndex <- gpu.FrameIndex + 1
        let time = gameTimeFor gpu.FrameIndex
        Raylib.BeginDrawing()

        try
          draw ctx time
        finally
          Rlgl.DrawRenderBatchActive()
          Raylib.EndDrawing()

      for _ = 1 to warmupFrames do
        drawOne()

      let before = GC.GetAllocatedBytesForCurrentThread()

      for _ = 1 to measuredFrames do
        drawOne()

      let total = GC.GetAllocatedBytesForCurrentThread() - before
      AllocMeasurement.create warmupFrames measuredFrames total)
