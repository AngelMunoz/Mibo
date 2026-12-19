namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =

  type ScreenshotSize = { Width: int; Height: int }

  let captureScreenshotToStream
    (device: GraphicsDevice, stream: Stream)
    : Result<ScreenshotSize, ScreenshotError> =
    let parameters = device.PresentationParameters
    let width = parameters.BackBufferWidth
    let height = parameters.BackBufferHeight

    if width <= 0 || height <= 0 then
      Error ScreenshotError.InvalidSize
    else
      let data = Array.zeroCreate<Color>(width * height)
      device.GetBackBufferData(data)

      use texture =
        new Texture2D(device, width, height, false, SurfaceFormat.Color)

      texture.SetData(data)
      texture.SaveAsPng(stream, width, height)
      Ok { Width = width; Height = height }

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
    let parameters = device.PresentationParameters

    if parameters.BackBufferWidth > 0 && parameters.BackBufferHeight > 0 then
      let dir = Path.GetDirectoryName(path)

      if not(String.IsNullOrEmpty dir) then
        Directory.CreateDirectory(dir) |> ignore

      use stream = File.Create(path)
      captureScreenshotToStream(device, stream) |> ignore

  let captureScreenshotPng
    (device: GraphicsDevice)
    : Result<ScreenshotPng, ScreenshotError> =
    try
      use stream = new MemoryStream()

      captureScreenshotToStream(device, stream)
      |> Result.map(fun size -> {
        Bytes = stream.ToArray()
        Width = size.Width
        Height = size.Height
      })
    with ex ->
      Error(ScreenshotError.EncodeFailed ex.Message)
