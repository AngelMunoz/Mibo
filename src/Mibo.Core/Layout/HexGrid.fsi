namespace Mibo.Layout

open System.Numerics

/// Hex grids are `CellGrid2D` grids with hex geometry. Author them with
/// `CellGrid2D.createHex` and the Flow DSL.
[<System.Obsolete("Hex grids are CellGrid2D with hex geometry: build with CellGrid2D.createHex and author with the Flow DSL")>]
type HexGrid<'T> = CellGrid2D<'T>

/// Compatibility surface for code written against the retired hex grid
/// record. Every function delegates to `CellGrid2D`.
[<System.Obsolete("Hex grids are CellGrid2D with hex geometry: build with CellGrid2D.createHex and author with the Flow DSL")>]
module HexGrid =
  /// Creates a hex grid. Prefer `CellGrid2D.createHex`.
  val create:
    width: int ->
    height: int ->
    size: float32 ->
    origin: Vector2 ->
    orientation: HexOrientation ->
      HexGrid<'T>

  val inline set:
    col: int -> row: int -> content: 'T -> grid: HexGrid<'T> -> unit

  val inline get: col: int -> row: int -> grid: HexGrid<'T> -> 'T voption
  val inline clear: col: int -> row: int -> grid: HexGrid<'T> -> unit
  val inline getWorldPos: col: int -> row: int -> grid: HexGrid<'T> -> Vector2

  val inline iter:
    [<InlineIfLambda>] action: (int -> int -> 'T -> unit) ->
    grid: HexGrid<'T> ->
      unit

  /// Iterates the cells that intersect a pixel rect, with hex-aware
  /// culling for both orientations.
  val inline iterVisible:
    left: float32 ->
    top: float32 ->
    right: float32 ->
    bottom: float32 ->
    [<InlineIfLambda>] action: (int -> int -> 'T -> unit) ->
    grid: HexGrid<'T> ->
      unit
