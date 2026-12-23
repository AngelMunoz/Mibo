module Mibo.Raylib.Tests.Layout3D

open Expecto
open System
open System.Numerics
open Raylib_cs
open Mibo.Layout
open Mibo.Layout3D
open Mibo.Elmish.Graphics3D
open Mibo.Elmish.Graphics

// Device-free helpers for instanced-renderer command-sequence tests.
// We assert command KIND and order only — never shader/mesh identity — so
// no GL context is needed and these run headless in CI.
let private dummyMesh() : Raylib_cs.Mesh = Unchecked.defaultof<_>
let private dummyMat() : Material3D = Unchecked.defaultof<_>
let private dummyShader() : Raylib_cs.Shader = Unchecked.defaultof<_>

let private cmdTag(cmd: Command3D) : string =
  match cmd with
  | Command3D.BeginEffect _ -> "begin"
  | Command3D.EndEffect -> "end"
  | Command3D.DrawMeshInstanced _ -> "draw"
  | _ -> "other"

let private cmdSequence(buf: RenderBuffer3D) = [|
  for i in 0 .. buf.Count - 1 -> cmdTag(buf.Item i)
|]

// Context builders — keep test bodies free of multi-line named-arg indentation pitfalls.
// Named args disambiguate the two InstancedRenderContext ctors (primary vs triple overload).
let private pairsFor(meshCount: int) : struct (Raylib_cs.Mesh * Material3D)[] = [|
  for _ in 1..meshCount -> struct (dummyMesh(), dummyMat())
|]

let private ctxFromPairs meshCount =
  let getMeshesAndMaterial: int -> struct (Raylib_cs.Mesh * Material3D)[] =
    fun _ -> pairsFor meshCount

  InstancedRenderContext<int, int>(
    getKey = id,
    getMeshesAndMaterial = getMeshesAndMaterial,
    getTransform = fun _ _ -> Matrix4x4.Identity
  )

let private twoCellFootprintGrid left right =
  let grid = CellGrid2D.create 8 1 (Vector2(16f, 16f)) Vector2.Zero

  CellGrid2D.set 0 0 left grid
  CellGrid2D.set 7 0 right grid
  grid

/// A grid whose cells state their own span: 0 is the identity, any other number
/// spans that many cells across two rows.
let private spanProjection(value: int) : InstanceSpan =
  if value = 0 then One else Span(value, 2)

let private spanGrid() =
  let grid = CellGrid2D.create 8 2 (Vector2(16f, 16f)) Vector2.Zero
  CellGrid2D.set 0 0 3 grid
  CellGrid2D.set 7 1 0 grid
  grid

let private scanSpans(grid: CellGrid2D<int>) : Occupancy =
  match Occupancy.scan spanProjection grid with
  | Ok occupancy -> occupancy
  | Error reason -> failtest(OccupancyError.format reason)

[<Tests>]
let tests =
  testList "Layout3D" [
    testList "InstancedRenderer3D" [
      testCase "RenderInstanced draws a 2D footprint grid, one draw per key"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let ctx = ctxFromPairs 1
        let grid = twoCellFootprintGrid 0 7

        ctx.RenderInstanced(buf, grid)

        Expect.equal buf.Count 2 "two keys → two draws"
        Expect.equal (cmdSequence buf) [| "draw"; "draw" |] "no effect scope"

      testCase "RenderWindowInstanced culls to the world-space window"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let ctx = ctxFromPairs 1
        let grid = twoCellFootprintGrid 0 7

        ctx.RenderWindowInstanced(buf, 0, 0, 100, 100, grid)
        Expect.equal buf.Count 1 "the far column is outside the window"

        ctx.RenderWindowInstanced(buf, 0, 0, 200, 200, grid)
        Expect.equal buf.Count 3 "both keys after the wide window re-renders"

      testCase
        "Draw.renderFootprintWindowInstanced routes through the SRTP witness"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let ctx = ctxFromPairs 1
        let grid = twoCellFootprintGrid 0 7

        Draw.renderFootprintWindowInstanced(buf, ctx, 0, 0, 100, 100, grid)
        |> ignore

        Expect.equal buf.Count 1 "the DSL call renders the windowed grid"

      testCase "an occupancy sizes an instance over its rectangle"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let seen = ResizeArray<CellRect>()

        let ctx =
          InstancedRenderContext<int, int>
            .Rect(
              getKey = id,
              getMeshesAndMaterial = (fun _ -> pairsFor 1),
              getTransform =
                (fun rect _ _ ->
                  seen.Add rect
                  Matrix4x4.Identity)
            )

        let grid = spanGrid()
        let occupancy = scanSpans grid

        ctx.RenderInstanced(buf, grid, occupancy)

        Expect.equal buf.Count 2 "one draw per key: the span and the plain cell"

        Expect.equal
          (List.ofSeq seen)
          [ { X = 0; Y = 0; W = 3; H = 2 }; { X = 7; Y = 1; W = 1; H = 1 } ]
          "each anchor's rectangle reaches the transform"

      testCase "a windowed occupancy draw keeps an anchor whose cell is outside"
      <| fun _ ->
        let ctx = ctxFromPairs 1
        let grid = spanGrid()
        let occupancy = scanSpans grid

        let drawn(left, top, right, bottom) =
          use buf = new RenderBuffer3D()

          ctx.RenderWindowInstanced(
            buf,
            left,
            top,
            right,
            bottom,
            grid,
            occupancy
          )

          buf.Count

        // cell (2,1) is covered by the span anchored at (0,0)
        Expect.equal
          (drawn(32, 16, 47, 31))
          1
          "the covered cell draws its anchor"

        // cell (5,0) is covered by nothing
        Expect.equal
          (drawn(80, 0, 95, 15))
          0
          "a window that touches no anchor draws nothing"

        // cell (7,1) is a plain instance of its own
        Expect.equal (drawn(112, 16, 127, 31)) 1 "a plain anchor draws itself"

      testCase "Draw.renderFootprintWindowInstanced routes the occupancy form"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let ctx = ctxFromPairs 1
        let grid = spanGrid()
        let occupancy = scanSpans grid

        Draw.renderFootprintWindowInstanced(
          buf,
          ctx,
          32,
          16,
          47,
          31,
          grid,
          occupancy
        )
        |> ignore

        Expect.equal buf.Count 1 "the DSL call renders the anchored window"

      testCase "the occupancy form renders an effect scope per key"
      <| fun _ ->
        use buf = new RenderBuffer3D()
        let ctx = ctxFromPairs 1
        let grid = spanGrid()
        let occupancy = scanSpans grid

        ctx.RenderWindowInstancedWithEffect(
          buf,
          0,
          0,
          400,
          400,
          grid,
          occupancy,
          (fun _ -> ValueSome(dummyShader()))
        )

        Expect.equal
          (cmdSequence buf)
          [| "begin"; "draw"; "end"; "begin"; "draw"; "end" |]
          "each key's draw is wrapped"

    ]

  ]
