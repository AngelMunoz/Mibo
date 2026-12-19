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

  let encodeColors(args: ScreenshotEncodeArgs) =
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
    : Result<ScreenshotSize, ScreenshotError> =
    let parameters = device.PresentationParameters
    let width = parameters.BackBufferWidth
    let height = parameters.BackBufferHeight

    if width <= 0 || height <= 0 then
      Error ScreenshotError.InvalidSize
    else
      let data = Array.zeroCreate<Color>(width * height)
      device.GetBackBufferData(data)

      encodeColors {
        Device = device
        Width = width
        Height = height
        Data = data
        Stream = stream
      }

      Ok { Width = width; Height = height }

  let useRenderTargetScreenshots() =
    PlatformInfo.GraphicsBackend = GraphicsBackend.Vulkan

  let mutable activeTarget: RenderTarget2D voption = ValueNone

  let internal currentOffscreenTarget() = activeTarget

  type internal OffscreenScreenshot =
    inherit IDisposable
    abstract BeginDraw: unit -> Result<unit, ScreenshotError>
    abstract EndDrawAndBlit: unit -> unit
    abstract RestoreTarget: unit -> unit
    abstract CapturePng: unit -> Result<ScreenshotPng, ScreenshotError>

  type OffscreenScreenshotState = {
    Device: GraphicsDevice
    mutable Target: RenderTarget2D voption
    mutable PreviousTarget: RenderTarget2D voption
    mutable Batch: SpriteBatch voption
    mutable Width: int
    mutable Height: int
  }

  module OffscreenScreenshot =

    let disposeTarget(state: OffscreenScreenshotState) =
      match state.Target with
      | ValueSome value ->
        value.Dispose()
        state.Target <- ValueNone
      | ValueNone -> ()

      state.Width <- 0
      state.Height <- 0

    let ensureTarget(state: OffscreenScreenshotState) =
      let parameters = state.Device.PresentationParameters
      let width = parameters.BackBufferWidth
      let height = parameters.BackBufferHeight

      if width <= 0 || height <= 0 then
        Error ScreenshotError.InvalidSize
      else
        match state.Target with
        | ValueSome value when value.Width = width && value.Height = height ->
          Ok()
        | _ ->
          disposeTarget state

          let value =
            new RenderTarget2D(
              state.Device,
              width,
              height,
              false,
              SurfaceFormat.Color,
              DepthFormat.Depth24
            )

          state.Target <- ValueSome value
          state.Width <- width
          state.Height <- height
          Ok()

    let ensureBatch(state: OffscreenScreenshotState) =
      match state.Batch with
      | ValueSome _ -> ()
      | ValueNone -> state.Batch <- ValueSome(new SpriteBatch(state.Device))

    let beginDraw(state: OffscreenScreenshotState) =
      match ensureTarget state with
      | Error error -> Error error
      | Ok() ->
        ensureBatch state

        match state.Target with
        | ValueSome value ->
          state.PreviousTarget <- activeTarget
          activeTarget <- ValueSome value
          state.Device.SetRenderTarget(value)
        | ValueNone -> ()

        Ok()

    let restoreTarget(state: OffscreenScreenshotState) =
      activeTarget <- state.PreviousTarget
      state.PreviousTarget <- ValueNone

      match activeTarget with
      | ValueSome target -> state.Device.SetRenderTarget(target)
      | ValueNone -> state.Device.SetRenderTarget(null)

    let endDrawAndBlit(state: OffscreenScreenshotState) =
      restoreTarget state

      match state.Target, state.Batch with
      | ValueSome value, ValueSome spriteBatch ->
        spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque)

        spriteBatch.Draw(
          value,
          Rectangle(0, 0, state.Width, state.Height),
          Color.White
        )

        spriteBatch.End()
      | _ -> ()

    let capturePng(state: OffscreenScreenshotState) =
      match state.Target with
      | ValueNone -> Error ScreenshotError.NoTarget
      | ValueSome value ->
        try
          let data = Array.zeroCreate<Color>(state.Width * state.Height)
          value.GetData(data)
          use stream = new MemoryStream()

          encodeColors {
            Device = state.Device
            Width = state.Width
            Height = state.Height
            Data = data
            Stream = stream
          }

          Ok {
            Bytes = stream.ToArray()
            Width = state.Width
            Height = state.Height
          }
        with ex ->
          Error(ScreenshotError.EncodeFailed ex.Message)

    let dispose(state: OffscreenScreenshotState) =
      activeTarget <- state.PreviousTarget
      state.PreviousTarget <- ValueNone
      disposeTarget state

      match state.Batch with
      | ValueSome value ->
        value.Dispose()
        state.Batch <- ValueNone
      | ValueNone -> ()

    let create(device: GraphicsDevice) : OffscreenScreenshot =
      let state: OffscreenScreenshotState = {
        Device = device
        Target = ValueNone
        PreviousTarget = ValueNone
        Batch = ValueNone
        Width = 0
        Height = 0
      }

      {
        new OffscreenScreenshot with
          member _.BeginDraw() = beginDraw state
          member _.EndDrawAndBlit() = endDrawAndBlit state
          member _.RestoreTarget() = restoreTarget state
          member _.CapturePng() = capturePng state
          member _.Dispose() = dispose state
      }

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
