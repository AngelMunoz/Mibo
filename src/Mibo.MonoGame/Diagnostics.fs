namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =

  type ScreenshotSize = { Width: int; Height: int }

  type ScreenshotEncodeArgs = {
    Device: GraphicsDevice
    Width: int
    Height: int
    Data: Color[]
    Stream: Stream
  }

  let encodeColors (args: ScreenshotEncodeArgs) =
    use texture =
      new Texture2D(
        args.Device,
        args.Width,
        args.Height,
        false,
        SurfaceFormat.Color
      )

    texture.SetData(args.Data)
    texture.SaveAsPng(args.Stream, args.Width, args.Height)

  let captureScreenshotToStream
    (device: GraphicsDevice, stream: Stream)
    : ScreenshotSize =
    let parameters = device.PresentationParameters
    let width = parameters.BackBufferWidth
    let height = parameters.BackBufferHeight

    let data = Array.zeroCreate<Color>(width * height)
    device.GetBackBufferData(data)
    encodeColors {
      Device = device
      Width = width
      Height = height
      Data = data
      Stream = stream
    }

    { Width = width; Height = height }

  let useRenderTargetScreenshots() =
    PlatformInfo.GraphicsBackend = GraphicsBackend.Vulkan

  let mutable activeTarget: RenderTarget2D voption = ValueNone

  let internal currentOffscreenTarget() = activeTarget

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

        encodeColors {
          Device = device
          Width = width
          Height = height
          Data = data
          Stream = stream
        }

        {
          Bytes = stream.ToArray()
          Width = width
          Height = height
        }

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
    captureScreenshotToStream(device, stream) |> ignore

  let captureScreenshotPng(device: GraphicsDevice) : ScreenshotPng =
    use stream = new MemoryStream()
    let size = captureScreenshotToStream(device, stream)

    {
      Bytes = stream.ToArray()
      Width = size.Width
      Height = size.Height
    }
