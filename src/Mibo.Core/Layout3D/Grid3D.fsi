namespace Mibo.Layout3D

open System.Numerics

/// A simple axis-aligned bounding box struct for volume queries.
[<NoComparison>]
[<Struct>]
type BoundingBox = { Min: Vector3; Max: Vector3 }

[<NoComparison>]
[<Struct>]
[<System.Obsolete("Author 3D as a 2D grid with per-column height")>]
type CellGrid3D<'T> = {
  Origin: Vector3
  CellSize: Vector3
  Width: int
  Height: int
  Depth: int
  Cells: 'T voption[]
}

[<System.Obsolete("Author 3D as a 2D grid with per-column height")>]
module CellGrid3D =
  val create:
    width: int ->
    height: int ->
    depth: int ->
    cellSize: Vector3 ->
    origin: Vector3 ->
      CellGrid3D<'T>

  val inline set:
    x: int -> y: int -> z: int -> content: 'T -> grid: CellGrid3D<'T> -> unit

  val inline get:
    x: int -> y: int -> z: int -> grid: CellGrid3D<'T> -> 'T voption

  val inline clear: x: int -> y: int -> z: int -> grid: CellGrid3D<'T> -> unit

  val inline getWorldPos< ^a, ^b, ^c, 'T
    when ^a: (static member op_Explicit: ^a -> float32)
    and ^b: (static member op_Explicit: ^b -> float32)
    and ^c: (static member op_Explicit: ^c -> float32)> :
    x: ^a -> y: ^b -> z: ^c -> grid: CellGrid3D<'T> -> Vector3

  val inline iter:
    [<InlineIfLambda>] action: (int -> int -> int -> 'T -> unit) ->
    grid: CellGrid3D<'T> ->
      unit

  val inline iterVolume:
    bounds: BoundingBox ->
    [<InlineIfLambda>] action: (int -> int -> int -> 'T -> unit) ->
    grid: CellGrid3D<'T> ->
      unit
