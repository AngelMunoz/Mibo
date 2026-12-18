namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =

  let private captureScreenshotToStream
    (device: GraphicsDevice)
    (stream: Stream)
    : struct (int * int) =
    let parameters = device.PresentationParameters
    let width = parameters.BackBufferWidth
    let height = parameters.BackBufferHeight

    let data = Array.zeroCreate<Color>(width * height)
    device.GetBackBufferData(data)

    use texture =
      new Texture2D(device, width, height, false, SurfaceFormat.Color)

    texture.SetData(data)
    texture.SaveAsPng(stream, width, height)
    struct (width, height)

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
