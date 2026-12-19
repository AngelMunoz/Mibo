module Mibo.MonoGame.VisualTests.VisualSmokeTests

open System
open System.IO
open System.Threading.Tasks
open Expecto
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open System.Numerics
open Mibo
open Mibo.Elmish
open Mibo.Elmish.Graphics
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D
open Mibo.Elmish.Graphics3D.Pipelines
open Mibo.Diagnostics
open Mibo.VisualTests

// XNA names that Mibo names shadow (Mibo.Color wins, Numerics vectors win).
type XnaColor = Microsoft.Xna.Framework.Color
type XnaVector3 = Microsoft.Xna.Framework.Vector3
type XnaMatrix = Microsoft.Xna.Framework.Matrix
type XnaRectangle = Microsoft.Xna.Framework.Rectangle

// ── Shared colors ────────────────────────────────────────────────

let private darkBlueMibo = Color.rgb 10uy 20uy 40uy
let private darkBlueXna = XnaColor(10, 20, 40, 255)
let private darkBlueRgba = RgbaColor.rgb 10uy 20uy 40uy
let private redMibo = Color.rgb 255uy 0uy 0uy
let private redXna = XnaColor(255, 0, 0, 255)
let private redRgba = RgbaColor.rgb 255uy 0uy 0uy
let private greenMibo = Color.rgb 0uy 255uy 0uy
let private greenRgba = RgbaColor.rgb 0uy 255uy 0uy
let yellowMibo = Color.rgb 255uy 255uy 0uy
let yellowRgba = RgbaColor.rgb 255uy 255uy 0uy
let private navyXna = XnaColor(10, 15, 30, 255)
let private navyRgba = RgbaColor.rgb 10uy 15uy 30uy

// ── Screenshot decoding ──────────────────────────────────────────

let decodePng(device: GraphicsDevice, png: byte[]) : CapturedFrame =
  use stream = new MemoryStream(png)
  use texture = Texture2D.FromStream(device, stream)
  let pixels = Array.zeroCreate<XnaColor>(texture.Width * texture.Height)
  texture.GetData(pixels)
  let bytes = Array.zeroCreate<byte>(pixels.Length * 4)

  for i = 0 to pixels.Length - 1 do
    let pixel = pixels[i]
    bytes[i * 4] <- pixel.R
    bytes[i * 4 + 1] <- pixel.G
    bytes[i * 4 + 2] <- pixel.B
    bytes[i * 4 + 3] <- pixel.A

  {
    Width = texture.Width
    Height = texture.Height
    Rgba = bytes
  }

// ── Renderer lifetime ────────────────────────────────────────────
// Renderer constructors and Dispose run GL calls, so both go through the
// main-thread dispatcher. Views only build CPU-side command data.

let private withRenderer2DAsync
  (dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>)
  (config: Renderer2DConfig)
  (view: GameContext -> unit -> RenderBuffer2D -> unit)
  (useRenderer: IRenderer<unit> -> Task<'T>)
  : Task<'T> = task {
  let! renderer =
    MonoGameHarness.runAsync dispatcher (fun _ ->
      Renderer2D.createWith config view)

  let! outcome = task {
    try
      let! result = useRenderer renderer
      return Ok result
    with ex ->
      return Error ex
  }

  do!
    MonoGameHarness.runAsync dispatcher (fun _ ->
      (renderer :?> IDisposable).Dispose())

  match outcome with
  | Ok result -> return result
  | Error ex -> return raise ex
}

let private withRenderer3DAsync
  (dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>)
  (config: Renderer3DConfig)
  (view: GameContext -> unit -> RenderBuffer3D -> unit)
  (useRenderer: IRenderer<unit> -> Task<'T>)
  : Task<'T> = task {
  let! renderer =
    MonoGameHarness.runAsync dispatcher (fun _ ->
      Renderer3D.createWith config (ForwardPipeline()) view)

  let! outcome = task {
    try
      let! result = useRenderer renderer
      return Ok result
    with ex ->
      return Error ex
  }

  do!
    MonoGameHarness.runAsync dispatcher (fun _ ->
      (renderer :?> IDisposable).Dispose())

  match outcome with
  | Ok result -> return result
  | Error ex -> return raise ex
}

// ── Shared 3D scene ──────────────────────────────────────────────

let private smoke3DConfig: Renderer3DConfig = { ClearColor = ValueSome navyXna }

let private smoke3DView
  (cube: PrimitiveMesh)
  (_ctx: GameContext)
  (_model: unit)
  (buffer: RenderBuffer3D)
  : unit =
  let camera =
    Camera3D.create (XnaVector3(0f, 1.5f, 4f)) XnaVector3.Zero (MathF.PI / 4f)

  let ambient =
    AmbientLight3D.create(Color.rgb 70uy 70uy 70uy)
    |> AmbientLight3D.withIntensity 0.6f

  let sun =
    DirectionalLight3D.create(Vector3.Normalize(Vector3(0.25f, -0.55f, -1f)))
    |> DirectionalLight3D.withColor Color.White
    |> DirectionalLight3D.withIntensity 1.2f
    |> DirectionalLight3D.withCastsShadows false

  let material = Material3D.colored(XnaColor(255, 110, 50, 255))

  buffer
    .beginCamera(camera)
    .setAmbientLight(ambient)
    .addDirectionalLight(sun)
    .meshSlice(cube, XnaMatrix.Identity, material)
    .endCamera()
    .drop()

// ── Parallel stress colors ───────────────────────────────────────

let private stressColors: (Color * RgbaColor)[] = [|
  (Color.rgb 255uy 0uy 0uy, RgbaColor.rgb 255uy 0uy 0uy)
  (Color.rgb 0uy 255uy 0uy, RgbaColor.rgb 0uy 255uy 0uy)
  (Color.rgb 0uy 0uy 255uy, RgbaColor.rgb 0uy 0uy 255uy)
  (Color.rgb 255uy 255uy 0uy, RgbaColor.rgb 255uy 255uy 0uy)
  (Color.rgb 255uy 0uy 255uy, RgbaColor.rgb 255uy 0uy 255uy)
  (Color.rgb 0uy 255uy 255uy, RgbaColor.rgb 0uy 255uy 255uy)
  (Color.rgb 255uy 255uy 255uy, RgbaColor.rgb 255uy 255uy 255uy)
  (Color.rgb 255uy 128uy 0uy, RgbaColor.rgb 255uy 128uy 0uy)
|]

// All 6 MonoGame visual smoke tests.
let tests(dispatcher: MainThreadGpuDispatcher<MonoGameGpuContext>) =
  testList "MonoGame visual smoke" [
    // ── Test 1: 2D clear, rects, Y orientation ───────────────────
    testTask "2D clear, solid rects, and top-down Y orientation" {
      let config: Renderer2DConfig = { ClearColor = ValueSome darkBlueXna }

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer
          .fillRect(32f, 32f, 64f, 64f, redMibo)
          .fillRect(160f, 160f, 64f, 64f, greenMibo)
          .drop()

      do!
        withRenderer2DAsync dispatcher config view (fun renderer -> task {
          let! frame =
            MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
              renderer.Draw(ctx, (), time))

          let expected = VisualAssert.solidFrame 256 256 darkBlueRgba

          VisualAssert.fillRect
            expected
            (PixelRegion.create 32 32 64 64)
            redRgba

          VisualAssert.fillRect
            expected
            (PixelRegion.create 160 160 64 64)
            greenRgba

          VisualAssert.withFailureArtifacts
            MonoGameHarness.backendName
            "2d-clear-rect-orientation"
            frame
            (ValueSome expected)
            (fun () ->
              VisualAssert.expectPixelNear
                frame
                64
                64
                redRgba
                2
                "top-left rect center is red"

              VisualAssert.expectPixelNear
                frame
                192
                192
                greenRgba
                2
                "bottom-right rect center is green"

              VisualAssert.expectPixelNear
                frame
                192
                64
                darkBlueRgba
                2
                "top-right stays the clear color"

              VisualAssert.expectFramesSimilar
                frame
                expected
                2
                0.0
                "full frame matches the expected layout")

          return ()
        })

      return ()
    }

    // ── Test 2: 2D post-process ──────────────────────────────────
    testTask "2D post-process pass tints the scene onto the backbuffer" {
      let config: Renderer2DConfig = {
        ClearColor = ValueSome(XnaColor(255, 255, 255, 255))
      }

      // Read on the main thread before the frame: the view runs on the main
      // thread, so it must not enqueue dispatcher work itself.
      let! (batch: SpriteBatch) =
        MonoGameHarness.runAsync dispatcher (fun gpu -> gpu.PostProcessBatch)

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer
          .postProcess(fun (pp: PostProcessContext2D) ->
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque)

            batch.Draw(
              pp.Source,
              XnaRectangle(0, 0, pp.Width, pp.Height),
              redXna
            )

            batch.End())
          .drop()

      do!
        withRenderer2DAsync dispatcher config view (fun renderer -> task {
          let! frame =
            MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
              renderer.Draw(ctx, (), time))

          let expected = VisualAssert.solidFrame 256 256 redRgba

          VisualAssert.withFailureArtifacts
            MonoGameHarness.backendName
            "2d-post-process"
            frame
            (ValueSome expected)
            (fun () ->
              VisualAssert.expectPixelNear
                frame
                128
                128
                redRgba
                4
                "center shows the tinted scene"

              VisualAssert.expectPixelNear
                frame
                4
                4
                redRgba
                4
                "corner shows the tinted scene"

              VisualAssert.expectFramesSimilar
                frame
                expected
                4
                0.0
                "full frame is the tinted scene")

          return ()
        })

      return ()
    }

    // ── Test 3: 3D lit PBR mesh ──────────────────────────────────
    testTask "3D lit PBR mesh renders with depth and directional lighting" {
      // Read on the main thread before the frame (see test 2).
      let! (cube: PrimitiveMesh) =
        MonoGameHarness.runAsync dispatcher (fun gpu -> gpu.Primitives.Cube)

      do!
        withRenderer3DAsync
          dispatcher
          smoke3DConfig
          (smoke3DView cube)
          (fun renderer -> task {
            let! frame =
              MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time))

            VisualAssert.withFailureArtifacts
              MonoGameHarness.backendName
              "3d-lit-pbr-mesh"
              frame
              ValueNone
              (fun () ->
                let center =
                  VisualAssert.regionAverage
                    frame
                    (PixelRegion.create 112 112 32 32)

                Expect.isTrue
                  (int center.R > int center.B + 40)
                  $"center region is lit reddish but got %A{center}."

                Expect.isTrue
                  (int center.R > 60)
                  $"center region is lit but got %A{center}."

                VisualAssert.expectPixelNear
                  frame
                  4
                  4
                  navyRgba
                  4
                  "top-left corner stays the clear color"

                VisualAssert.expectPixelNear
                  frame
                  250
                  250
                  navyRgba
                  4
                  "bottom-right corner stays the clear color")

            return ()
          })

      return ()
    }

    // ── Test 4: parallel batch stress ────────────────────────────
    testTask "parallel batch stress: 8 concurrent renders keep their own colors" {
      let config: Renderer2DConfig = {
        ClearColor = ValueSome(XnaColor(0, 0, 0, 255))
      }

      let createTasks =
        stressColors
        |> Array.map(fun (color, _) ->
          MonoGameHarness.runAsync dispatcher (fun _ ->
            (Renderer2D.createWith config (fun _ _ (buffer: RenderBuffer2D) ->
              buffer.fillRect(0f, 0f, 256f, 256f, color).drop())
            : IRenderer<unit>)))

      let! (renderers: IRenderer<unit>[]) = Task.WhenAll(createTasks)

      let! outcome = task {
        try
          let renderTasks =
            renderers
            |> Array.map(fun (renderer: IRenderer<unit>) ->
              MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time)))

          let! frames = Task.WhenAll(renderTasks)

          for i = 0 to frames.Length - 1 do
            let (_, expected) = stressColors[i]
            let frame = frames[i]

            VisualAssert.withFailureArtifacts
              MonoGameHarness.backendName
              $"parallel-stress-task-{i}"
              frame
              ValueNone
              (fun () ->
                VisualAssert.expectPixelNear
                  frame
                  128
                  128
                  expected
                  2
                  $"task {i} center keeps its own color"

                VisualAssert.expectPixelNear
                  frame
                  0
                  0
                  expected
                  2
                  $"task {i} corner keeps its own color")

          return Ok()
        with ex ->
          return Error ex
      }

      let disposeTasks =
        renderers
        |> Array.map(fun (renderer: IRenderer<unit>) ->
          MonoGameHarness.runAsync dispatcher (fun _ ->
            (renderer :?> IDisposable).Dispose()))

      let! _disposed = Task.WhenAll(disposeTasks)

      match outcome with
      | Ok() -> return ()
      | Error ex -> return raise ex
    }

    // ── Test 5: allocation probe + PNG sample ────────────────────
    testTask "steady-state frame allocation probe and PNG sample" {
      let config: Renderer2DConfig = {
        ClearColor = ValueSome(XnaColor(0, 0, 0, 255))
      }

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer.fillRect(64f, 64f, 128f, 128f, redMibo).drop()

      do!
        withRenderer2DAsync dispatcher config view (fun renderer -> task {
          let! measurement =
            MonoGameHarness.measureAllocationsAsync
              dispatcher
              5
              20
              (fun ctx time -> renderer.Draw(ctx, (), time))

          VisualAssert.expectAllocations measurement 20
          return ()
        })

      // Read on the main thread before the frame (see test 2).
      let! (cube: PrimitiveMesh) =
        MonoGameHarness.runAsync dispatcher (fun gpu -> gpu.Primitives.Cube)

      do!
        withRenderer3DAsync
          dispatcher
          smoke3DConfig
          (smoke3DView cube)
          (fun renderer -> task {
            let! frame =
              MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time))

            let path =
              Path.Combine(
                VisualAssert.backendDir MonoGameHarness.backendName,
                "smoke-3d.png"
              )

            VisualAssert.writeFramePng path frame
            let bytes = File.ReadAllBytes(path)

            Expect.isTrue
              (bytes.Length > 100)
              $"smoke-3d.png has %d{bytes.Length} bytes."

            Expect.equal (bytes[0..7]) PngCodec.magicHeader "PNG magic header"
            return ()
          })

      return ()
    }

    // ── Test 6: screenshot capture ───────────────────────────────
    testTask "screenshot capture matches top-down readback and in-memory PNG" {
      let config: Renderer2DConfig = { ClearColor = ValueSome darkBlueXna }

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer
          .fillRect(32f, 32f, 64f, 64f, redMibo)
          .fillRect(160f, 160f, 64f, 64f, greenMibo)
          .fillRect(160f, 32f, 64f, 32f, yellowMibo)
          .drop()

      let expected = VisualAssert.solidFrame 256 256 darkBlueRgba

      VisualAssert.fillRect expected (PixelRegion.create 32 32 64 64) redRgba

      VisualAssert.fillRect
        expected
        (PixelRegion.create 160 160 64 64)
        greenRgba

      VisualAssert.fillRect
        expected
        (PixelRegion.create 160 32 64 32)
        yellowRgba

      let path =
        Path.Combine(
          VisualAssert.artifactsDir
            MonoGameHarness.backendName
            "screenshot-capture",
          "capture.png"
        )

      // Start from a clean file so the test proves the capture wrote it.
      if File.Exists(path) then
        File.Delete(path)

      let mutable pngBytes = Array.empty<byte>
      let mutable pngWidth = 0
      let mutable pngHeight = 0

      do!
        withRenderer2DAsync dispatcher config view (fun renderer -> task {
          let! (device: GraphicsDevice) =
            MonoGameHarness.runAsync dispatcher (fun gpu -> gpu.Device)

          let! frame =
            MonoGameHarness.renderFrameAsync dispatcher (fun ctx time ->
              renderer.Draw(ctx, (), time)
              MonoGameDiagnostics.captureScreenshot device path

              match MonoGameDiagnostics.captureScreenshotPng device with
              | Ok png ->
                pngBytes <- png.Bytes
                pngWidth <- png.Width
                pngHeight <- png.Height
              | Error error ->
                failtest
                  $"In-memory PNG capture failed: {ScreenshotError.message error}")

          Expect.isTrue (File.Exists path) $"captureScreenshot wrote %s{path}."

          let fileBytes = File.ReadAllBytes path

          let! decodedFile, decodedPng =
            MonoGameHarness.runAsync dispatcher (fun gpu ->
              decodePng(gpu.Device, fileBytes),
              decodePng(gpu.Device, pngBytes))

          Expect.equal
            decodedFile.Width
            frame.Width
            "decoded file capture has the back-buffer width"

          Expect.equal
            decodedFile.Height
            frame.Height
            "decoded file capture has the back-buffer height"

          Expect.equal
            pngWidth
            frame.Width
            "captureScreenshotPng reports the back-buffer width"

          Expect.equal
            pngHeight
            frame.Height
            "captureScreenshotPng reports the back-buffer height"

          VisualAssert.withFailureArtifacts
            MonoGameHarness.backendName
            "screenshot-capture"
            frame
            (ValueSome expected)
            (fun () ->
              VisualAssert.expectPixelNear
                decodedFile
                64
                64
                redRgba
                2
                "top-left rect center is red"

              VisualAssert.expectPixelNear
                decodedFile
                64
                192
                darkBlueRgba
                2
                "(64,192) stays the clear color"

              VisualAssert.expectPixelNear
                decodedFile
                192
                64
                darkBlueRgba
                2
                "(192,64) stays the clear color"

              VisualAssert.expectPixelNear
                decodedFile
                192
                192
                greenRgba
                2
                "bottom-right rect center is green"

              VisualAssert.expectPixelNear
                decodedFile
                192
                48
                yellowRgba
                2
                "top-right rect center is yellow"

              VisualAssert.expectFramesSimilar
                decodedFile
                frame
                2
                0.0
                "decoded file capture matches the top-down readback"

              VisualAssert.expectFramesSimilar
                decodedPng
                decodedFile
                2
                0.0
                "in-memory PNG capture matches the file capture"

              VisualAssert.expectFramesSimilar
                decodedFile
                expected
                2
                0.0
                "decoded capture matches the expected layout")

          return ()
        })

      return ()
    }
  ]
