namespace Mibo.Layout3D

open System.Numerics
open Mibo.Layout

[<NoComparison>]
[<Struct>]
[<System.Obsolete("Author 3D as a 2D grid with per-column height")>]
type HexGrid3D<'T> = {
  Origin: Vector3
  HexSize: float32
  LayerHeight: float32
  Orientation: HexOrientation
  Width: int
  Height: int
  Depth: int
  Cells: 'T voption[]
}

[<System.Obsolete("Author 3D as a 2D grid with per-column height")>]
module HexGrid3D =
  val create:
    width: int ->
    height: int ->
    depth: int ->
    hexSize: float32 ->
    layerHeight: float32 ->
    origin: Vector3 ->
    orientation: HexOrientation ->
      HexGrid3D<'T>

  val inline set:
    col: int ->
    row: int ->
    layer: int ->
    content: 'T ->
    grid: HexGrid3D<'T> ->
      unit

  val inline get:
    col: int -> row: int -> layer: int -> grid: HexGrid3D<'T> -> 'T voption

  val inline clear:
    col: int -> row: int -> layer: int -> grid: HexGrid3D<'T> -> unit

  val inline getWorldPos< ^a, 'T
    when ^a: (static member op_Explicit: ^a -> float32)> :
    col: int -> row: int -> layer: ^a -> grid: HexGrid3D<'T> -> Vector3

  val inline iter:
    [<InlineIfLambda>] action: (int -> int -> int -> 'T -> unit) ->
    grid: HexGrid3D<'T> ->
      unit

  val inline iterVolume:
    bounds: BoundingBox ->
    [<InlineIfLambda>] action: (int -> int -> int -> 'T -> unit) ->
    grid: HexGrid3D<'T> ->
      unit
