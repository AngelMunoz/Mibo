namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =

  let private encodeColors
    (device: GraphicsDevice)
    (width: int)
    (height: int)
    (data: Color[])
    (stream: Stream)
    =
    use texture =
      new Texture2D(device, width, height, false, SurfaceFormat.Color)

    texture.SetData(data)
    texture.SaveAsPng(stream, width, height)

  let private captureScreenshotToStream
    (device: GraphicsDevice)
    (stream: Stream)
    : struct (int * int) =
    let parameters = device.PresentationParameters
    let width = parameters.BackBufferWidth
    let height = parameters.BackBufferHeight

    let data = Array.zeroCreate<Color>(width * height)
    device.GetBackBufferData(data)
    encodeColors device width height data stream
    struct (width, height)

  /// <summary>
  /// Returns true when the active backend needs the offscreen render-target
  /// path for screenshots.
  /// </summary>
  let useRenderTargetScreenshots() =
    PlatformInfo.GraphicsBackend = GraphicsBackend.Vulkan

  let mutable private activeTarget: RenderTarget2D voption = ValueNone

  let internal currentOffscreenTarget() = activeTarget

  /// <summary>
  /// An offscreen target and full-screen blit for MonoGame Vulkan screenshots.
  /// </summary>
  type internal OffscreenScreenshot(device: GraphicsDevice) =
    let mutable target: RenderTarget2D voption = ValueNone
    let mutable batch: SpriteBatch voption = ValueNone
    let mutable size = struct (0, 0)

    let disposeTarget() =
      match target with
      | ValueSome value ->
        value.Dispose()
        target <- ValueNone
      | ValueNone -> ()

      size <- struct (0, 0)

    let ensureTarget() =
      let parameters = device.PresentationParameters
      let width = parameters.BackBufferWidth
      let height = parameters.BackBufferHeight

      if width <= 0 || height <= 0 then
        invalidOp "The back buffer has no valid size."

      match target with
      | ValueSome value when value.Width = width && value.Height = height -> ()
      | _ ->
        disposeTarget()

        let value =
          new RenderTarget2D(
            device,
            width,
            height,
            false,
            SurfaceFormat.Color,
            DepthFormat.Depth24
          )

        target <- ValueSome value
        size <- struct (width, height)

    let ensureBatch() =
      match batch with
      | ValueSome _ -> ()
      | ValueNone -> batch <- ValueSome(new SpriteBatch(device))

    member _.BeginDraw() =
      ensureTarget()
      ensureBatch()

      match target with
      | ValueSome value ->
        activeTarget <- ValueSome value
        device.SetRenderTarget(value)
      | ValueNone -> ()

    member _.EndDrawAndBlit() =
      activeTarget <- ValueNone
      device.SetRenderTarget(null)

      match target, batch with
      | ValueSome value, ValueSome spriteBatch ->
        let struct (width, height) = size
        spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque)
        spriteBatch.Draw(value, Rectangle(0, 0, width, height), Color.White)
        spriteBatch.End()
      | _ -> ()

    member _.CapturePng() =
      match target with
      | ValueNone -> invalidOp "No offscreen screenshot target is active."
      | ValueSome value ->
        let struct (width, height) = size
        let data = Array.zeroCreate<Color>(width * height)
        value.GetData(data)
        use stream = new MemoryStream()
        encodeColors device width height data stream
        struct (stream.ToArray(), width, height)

    interface IDisposable with
      member _.Dispose() =
        activeTarget <- ValueNone
        disposeTarget()

        match batch with
        | ValueSome value ->
          value.Dispose()
          batch <- ValueNone
        | ValueNone -> ()

  /// <summary>
  /// Saves the back buffer to a PNG file at the given path.
  /// </summary>
  /// <param name="device">The graphics device of the running game.</param>
  /// <param name="path">The file path. A missing directory is created.</param>
  /// <remarks>
  /// Call this at the end of draw, before the framework presents the frame.
  /// The readback and the PNG encoding run on the calling thread, so expect
  /// one slow frame per capture.
  /// </remarks>
  let captureScreenshot (device: GraphicsDevice) (path: string) : unit =
    let dir = Path.GetDirectoryName(path)

    if not(String.IsNullOrEmpty dir) then
      Directory.CreateDirectory(dir) |> ignore

    use stream = File.Create(path)
    captureScreenshotToStream device stream |> ignore

  /// <summary>
  /// Encodes the back buffer to PNG bytes.
  /// </summary>
  /// <param name="device">The graphics device of the running game.</param>
  /// <returns>The PNG bytes, back-buffer width, and back-buffer height.</returns>
  /// <remarks>
  /// Call this at the end of draw, before the framework presents the frame.
  /// The readback and the PNG encoding run on the calling thread, so expect
  /// one slow frame per capture.
  /// </remarks>
  let captureScreenshotPng
    (device: GraphicsDevice)
    : struct (byte[] * int * int) =
    use stream = new MemoryStream()
    let struct (width, height) = captureScreenshotToStream device stream
    struct (stream.ToArray(), width, height)
