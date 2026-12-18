namespace Mibo.Layout

open System.Numerics

/// The orientation of a hex grid's cells.
[<Struct>]
type HexOrientation =
  | PointyTop
  | FlatTop

/// The geometry of a `CellGrid2D`. Hexagons are stored as offset columns
/// and rows in the same rectangular array as squares, so cell storage and
/// layout authoring are identical; only world positions and spatial
/// queries differ.
[<Struct>]
type CellGeometry =
  | Square
  | Hex of orientation: HexOrientation

/// Hex construction parameters for `CellGrid2D.createHex`: the cell
/// orientation, the extents in cells, the hex radius (center to corner),
/// and the world-space origin.
[<NoComparison>]
[<Struct>]
type HexSpec = {
  Orientation: HexOrientation
  Width: int
  Height: int
  Radius: float32
  Origin: Vector2
}

/// A 2D grid of optional cells. Square by default; `CellGrid2D.createHex`
/// builds the hex variant over the same storage.
type CellGrid2D<'T> = {
  Origin: Vector2
  CellSize: Vector2
  Geometry: CellGeometry
  Width: int
  Height: int
  Cells: 'T voption[]
}

module CellGrid2D =
  /// Creates a square grid. `cellSize` is the cell's width and height.
  val create:
    width: int ->
    height: int ->
    cellSize: Vector2 ->
    origin: Vector2 ->
      CellGrid2D<'T>

  /// Creates a hex grid: hexagons of the spec's `Radius` (center to corner)
  /// stored as offset columns and rows. `CellSize` holds the hexagon's
  /// bounding box.
  val createHex: spec: HexSpec -> CellGrid2D<'T>
  /// The hex orientation of a hex-geometry grid. Throws for square grids.
  val hexOrientation: grid: CellGrid2D<'T> -> HexOrientation
  /// The hex radius (center to corner) of a hex-geometry grid. Throws for
  /// square grids.
  val hexRadius: grid: CellGrid2D<'T> -> float32

  /// Writes `content` into one cell. Out-of-range coordinates are
  /// ignored, so a section walk needs no bounds check.
  val inline set:
    x: int -> y: int -> content: 'T -> grid: CellGrid2D<'T> -> unit

  /// Reads one cell. Answers `ValueNone` for an empty cell and for
  /// out-of-range coordinates.
  val inline get: x: int -> y: int -> grid: CellGrid2D<'T> -> 'T voption
  /// Empties one cell. Out-of-range coordinates are ignored.
  val inline clear: x: int -> y: int -> grid: CellGrid2D<'T> -> unit
  /// The world position of a cell. Square grids step by `CellSize`; hex
  /// grids stagger every other row (pointy top) or column (flat top).
  val inline getWorldPos: x: int -> y: int -> grid: CellGrid2D<'T> -> Vector2

  /// Calls `action` once per populated cell, in row-major order, with
  /// the cell's coordinates and content. Empty cells are skipped.
  val inline iter:
    [<InlineIfLambda>] action: (int -> int -> 'T -> unit) ->
    grid: CellGrid2D<'T> ->
      unit

  /// The inclusive cell range a world-space pixel rect touches. Square grids
  /// map the rect through the origin and the cell size; hex grids stagger
  /// every other row or column, so the range is padded by one cell on each
  /// axis. The bounds are conservative: the range may include cells whose
  /// hexagon does not touch the rect, but never misses one that does.
  ///
  /// The tuple is `struct (startX, endX, startY, endY)`, ready for the two
  /// loops a window walk runs — `CellGrid2D.iterVisible` and
  /// `Occupancy.iterInWindow` both read it.
  val visibleRange:
    left: int ->
    top: int ->
    right: int ->
    bottom: int ->
    grid: CellGrid2D<'T> ->
      struct (int * int * int * int)

  /// Iterates the cells that intersect a pixel rect, with orientation-aware
  /// culling for hex grids (every other row or column staggers, so the
  /// window is padded by one cell on each axis). The bounds are
  /// conservative: the window may include cells whose hexagon does not
  /// touch the rect, but never misses one that does.
  val inline iterVisible:
    left: int ->
    top: int ->
    right: int ->
    bottom: int ->
    [<InlineIfLambda>] action: (int -> int -> 'T -> unit) ->
    grid: CellGrid2D<'T> ->
      unit
