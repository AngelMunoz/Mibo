module Mibo.Raylib.VisualTests.VisualSmokeTests

open System
open System.IO
open System.Numerics
open System.Threading.Tasks
open Expecto
open Raylib_cs
open Mibo
open Mibo.Elmish
open Mibo.Elmish.Graphics
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D
open Mibo.Elmish.Graphics3D.Pipelines
open Mibo.Diagnostics
open Mibo.VisualTests

// ── Shared colors ────────────────────────────────────────────────
// NOTE: raylib's named colors are NOT pure primaries (Color.Red is
// 230,41,55), so exact-color tests build colors from explicit bytes.

let private darkBlueMibo = Color.rgb 10uy 20uy 40uy
let private darkBlueRl = Raylib_cs.Color(10, 20, 40, 255)
let private darkBlueRgba = RgbaColor.rgb 10uy 20uy 40uy
let private redMibo = Color.rgb 255uy 0uy 0uy
let private redRl = Raylib_cs.Color(255, 0, 0, 255)
let private redRgba = RgbaColor.rgb 255uy 0uy 0uy
let private greenMibo = Color.rgb 0uy 255uy 0uy
let private greenRgba = RgbaColor.rgb 0uy 255uy 0uy
let private navyRl = Raylib_cs.Color(10, 15, 30, 255)
let private navyRgba = RgbaColor.rgb 10uy 15uy 30uy

// ── Screenshot decoding ──────────────────────────────────────────

let decodePng(png: byte[]) : CapturedFrame =
  let image = Raylib.LoadImageFromMemory(".png", png)

  try
    let bytes = Array.zeroCreate<byte>(image.Width * image.Height * 4)

    for y = 0 to image.Height - 1 do
      for x = 0 to image.Width - 1 do
        let color = Raylib.GetImageColor(image, x, y)
        let i = (y * image.Width + x) * 4
        bytes[i] <- color.R
        bytes[i + 1] <- color.G
        bytes[i + 2] <- color.B
        bytes[i + 3] <- color.A

    {
      Width = image.Width
      Height = image.Height
      Rgba = bytes
    }
  finally
    Raylib.UnloadImage image

// ── Renderer lifetime ────────────────────────────────────────────
// Renderer constructors and Dispose run GL calls, so both go through the
// main-thread dispatcher. Views only build CPU-side command data.

let private withRenderer2DAsync
  (dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>)
  (config: Renderer2DConfig)
  (view: GameContext -> unit -> RenderBuffer2D -> unit)
  (useRenderer: IRenderer<unit> -> Task<'T>)
  : Task<'T> = task {
  let! renderer =
    RaylibHarness.runAsync dispatcher (fun _ ->
      Renderer2D.createWith config view)

  let! outcome = task {
    try
      let! result = useRenderer renderer
      return Ok result
    with ex ->
      return Error ex
  }

  do!
    RaylibHarness.runAsync dispatcher (fun _ ->
      (renderer :?> IDisposable).Dispose())

  match outcome with
  | Ok result -> return result
  | Error ex -> return raise ex
}

let private withRenderer3DAsync
  (dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>)
  (config: Renderer3DConfig)
  (view: GameContext -> unit -> RenderBuffer3D -> unit)
  (useRenderer: IRenderer<unit> -> Task<'T>)
  : Task<'T> = task {
  let! renderer =
    RaylibHarness.runAsync dispatcher (fun _ ->
      Renderer3D.createWith config (ForwardPbrPipeline()) view)

  let! outcome = task {
    try
      let! result = useRenderer renderer
      return Ok result
    with ex ->
      return Error ex
  }

  do!
    RaylibHarness.runAsync dispatcher (fun _ ->
      (renderer :?> IDisposable).Dispose())

  match outcome with
  | Ok result -> return result
  | Error ex -> return raise ex
}

// ── Shared 3D scene ──────────────────────────────────────────────

let private smoke3DConfig: Renderer3DConfig = { ClearColor = ValueSome navyRl }

let private smoke3DView
  (_ctx: GameContext)
  (_model: unit)
  (buffer: RenderBuffer3D)
  : unit =
  let camera = Camera3D.create (Vector3(0f, 1.5f, 4f)) Vector3.Zero 45f

  let ambient =
    AmbientLight3D.create(Color.rgb 70uy 70uy 70uy)
    |> AmbientLight3D.withIntensity 0.6f

  let sun =
    DirectionalLight3D.create(Vector3.Normalize(Vector3(0.25f, -0.55f, -1f)))
    |> DirectionalLight3D.withColor Color.White
    |> DirectionalLight3D.withIntensity 1.2f
    |> DirectionalLight3D.withCastsShadows false

  let material = Material3D.colored(Raylib_cs.Color(255, 110, 50, 255))

  buffer
    .beginCamera(camera)
    .setAmbientLight(ambient)
    .addDirectionalLight(sun)
    .mesh(Primitive3D.cube, Matrix4x4.Identity, material)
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

// All 6 raylib visual smoke tests.
let tests(dispatcher: MainThreadGpuDispatcher<RaylibGpuContext>) =
  testList "Raylib visual smoke" [
    // ── Test 1: 2D clear, rects, Y orientation ───────────────────
    testTask "2D clear, solid rects, and top-down Y orientation" {
      let config: Renderer2DConfig = { ClearColor = ValueSome darkBlueRl }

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
            RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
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
            RaylibHarness.backendName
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
        ClearColor = ValueSome(Raylib_cs.Color(255, 255, 255, 255))
      }

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer
          .postProcess(fun (pp: PostProcessContext2D) ->
            // Render-target rows need a vertical flip for the backbuffer.
            let src = Rectangle(0f, 0f, float32 pp.Width, -float32 pp.Height)

            Raylib.DrawTextureRec(pp.Source.Texture, src, Vector2.Zero, redRl))
          .drop()

      do!
        withRenderer2DAsync dispatcher config view (fun renderer -> task {
          let! frame =
            RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
              renderer.Draw(ctx, (), time))

          let expected = VisualAssert.solidFrame 256 256 redRgba

          VisualAssert.withFailureArtifacts
            RaylibHarness.backendName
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
      do!
        withRenderer3DAsync
          dispatcher
          smoke3DConfig
          smoke3DView
          (fun renderer -> task {
            let! frame =
              RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time))

            VisualAssert.withFailureArtifacts
              RaylibHarness.backendName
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
        ClearColor = ValueSome(Raylib_cs.Color(0, 0, 0, 255))
      }

      let createTasks =
        stressColors
        |> Array.map(fun (color, _) ->
          RaylibHarness.runAsync dispatcher (fun _ ->
            (Renderer2D.createWith config (fun _ _ (buffer: RenderBuffer2D) ->
              buffer.fillRect(0f, 0f, 256f, 256f, color).drop())
            : IRenderer<unit>)))

      let! (renderers: IRenderer<unit>[]) = Task.WhenAll(createTasks)

      let! outcome = task {
        try
          let renderTasks =
            renderers
            |> Array.map(fun (renderer: IRenderer<unit>) ->
              RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time)))

          let! frames = Task.WhenAll(renderTasks)

          for i = 0 to frames.Length - 1 do
            let (_, expected) = stressColors[i]
            let frame = frames[i]

            VisualAssert.withFailureArtifacts
              RaylibHarness.backendName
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
          RaylibHarness.runAsync dispatcher (fun _ ->
            (renderer :?> IDisposable).Dispose()))

      let! _disposed = Task.WhenAll(disposeTasks)

      match outcome with
      | Ok() -> return ()
      | Error ex -> return raise ex
    }

    // ── Test 5: allocation probe + PNG sample ────────────────────
    testTask "steady-state frame allocation probe and PNG sample" {
      let config: Renderer2DConfig = {
        ClearColor = ValueSome(Raylib_cs.Color(0, 0, 0, 255))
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
            RaylibHarness.measureAllocationsAsync
              dispatcher
              5
              20
              (fun ctx time -> renderer.Draw(ctx, (), time))

          VisualAssert.expectAllocations measurement 20
          return ()
        })

      do!
        withRenderer3DAsync
          dispatcher
          smoke3DConfig
          smoke3DView
          (fun renderer -> task {
            let! frame =
              RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
                renderer.Draw(ctx, (), time))

            let path =
              Path.Combine(
                VisualAssert.backendDir RaylibHarness.backendName,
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

    // ── Test 6: screenshot capture flushes pending geometry ─────
    testTask
      "screenshot capture includes freshly drawn rectangles before frame end" {
      let config: Renderer2DConfig = { ClearColor = ValueSome darkBlueRl }

      let view
        (_ctx: GameContext)
        (_model: unit)
        (buffer: RenderBuffer2D)
        : unit =
        buffer
          .fillRect(32f, 32f, 64f, 64f, redMibo)
          .fillRect(160f, 160f, 64f, 64f, greenMibo)
          .drop()

      let expected = VisualAssert.solidFrame 256 256 darkBlueRgba

      VisualAssert.fillRect expected (PixelRegion.create 32 32 64 64) redRgba

      VisualAssert.fillRect
        expected
        (PixelRegion.create 160 160 64 64)
        greenRgba

      let path =
        Path.Combine(
          VisualAssert.artifactsDir
            RaylibHarness.backendName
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
          let! frame =
            RaylibHarness.renderFrameAsync dispatcher (fun ctx time ->
              renderer.Draw(ctx, (), time)

              // Capture before any other flush. Only the capture's own
              // DrawRenderBatchActive call can make the queued rects visible.
              match RaylibDiagnostics.captureScreenshotPng() with
              | Ok png ->
                pngBytes <- png.Bytes
                pngWidth <- png.Width
                pngHeight <- png.Height
              | Error error ->
                failtest
                  $"In-memory PNG capture failed: {ScreenshotError.message error}"

              // Cover the file capture API after the PNG flush happened.
              RaylibDiagnostics.captureScreenshot path)

          Expect.isTrue (File.Exists path) $"captureScreenshot wrote %s{path}."

          let fileBytes = File.ReadAllBytes path

          let! decodedPng, decodedFile =
            RaylibHarness.runAsync dispatcher (fun _ ->
              decodePng pngBytes, decodePng fileBytes)

          Expect.equal
            decodedPng.Width
            frame.Width
            "decoded capture has the render width"

          Expect.equal
            decodedPng.Height
            frame.Height
            "decoded capture has the render height"

          Expect.equal
            pngWidth
            frame.Width
            "captureScreenshotPng reports the render width"

          Expect.equal
            pngHeight
            frame.Height
            "captureScreenshotPng reports the render height"

          VisualAssert.withFailureArtifacts
            RaylibHarness.backendName
            "screenshot-capture"
            frame
            (ValueSome expected)
            (fun () ->
              VisualAssert.expectPixelNear
                decodedPng
                64
                64
                redRgba
                2
                "top-left rect center is red"

              VisualAssert.expectPixelNear
                decodedPng
                64
                192
                darkBlueRgba
                2
                "(64,192) stays the clear color"

              VisualAssert.expectPixelNear
                decodedPng
                192
                64
                darkBlueRgba
                2
                "(192,64) stays the clear color"

              VisualAssert.expectPixelNear
                decodedPng
                192
                192
                greenRgba
                2
                "bottom-right rect center is green"

              Expect.equal
                (VisualAssert.matchRatio
                  decodedPng
                  (PixelRegion.create 32 32 64 64)
                  redRgba
                  2)
                1.0
                "the red rect covers its full 64x64 region"

              Expect.equal
                (VisualAssert.matchRatio
                  decodedPng
                  (PixelRegion.create 96 32 8 64)
                  redRgba
                  2)
                0.0
                "no red pixels start right of the 64px wide rect"

              Expect.equal
                (VisualAssert.matchRatio
                  decodedPng
                  (PixelRegion.create 32 96 64 8)
                  redRgba
                  2)
                0.0
                "no red pixels start below the 64px tall rect"

              VisualAssert.expectFramesSimilar
                decodedPng
                frame
                2
                0.0
                "decoded capture matches the top-down readback"

              VisualAssert.expectFramesSimilar
                decodedFile
                decodedPng
                2
                0.0
                "file capture matches the in-memory PNG capture"

              VisualAssert.expectFramesSimilar
                decodedPng
                expected
                2
                0.0
                "decoded capture matches the expected layout")

          return ()
        })

      return ()
    }
  ]
