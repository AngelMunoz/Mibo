namespace Mibo.Layout

/// How many cells one drawn instance covers.
[<Struct>]
type InstanceSpan =
  /// A rectangle of offset cells on a square grid, growing toward +X and +Z
  /// from the anchor cell.
  | Span of across: int * deep: int
  /// A disc of hex steps on a hex grid, centred on the anchor cell. The
  /// bounding rectangle is `(x - r, y - r, 2r + 1, 2r + 1)` in offset space.
  | Radius of r: int
  /// The identity: the anchor cell only. `Span(1, 1)` and `Radius 0` mean the
  /// same thing, so a computed span needs no special case.
  | One

/// Typed failure returned by `Occupancy.scan` when a span cannot be placed on a grid.
[<RequireQualifiedAccess>]
type OccupancyError =
  /// A square `Span` was placed on a hex grid.
  | SpanRequiresSquare of at: CellPoint * span: InstanceSpan
  /// A hex `Radius` was placed on a square grid.
  | RadiusRequiresHex of at: CellPoint * span: InstanceSpan
  /// A span covered fewer than one cell.
  | EmptySpan of at: CellPoint * span: InstanceSpan
  /// A span's bounding rectangle extended outside the grid.
  | OutOfBounds of
    at: CellPoint *
    rect: CellRect *
    gridWidth: int *
    gridHeight: int
  /// Two spans claimed the same cell.
  | Overlap of at: CellPoint * other: CellPoint

module OccupancyError =
  /// Formats an `OccupancyError` as a human-readable diagnostic message.
  val format: error: OccupancyError -> string

/// The occupancy a build derives from a painted grid: the cell of every drawn
/// instance, the rectangle each one covers, and which instance owns each cell.
/// A plain cell owns itself; a spanning cell owns its whole rectangle.
///
/// Every cell that carries a value also carries an owner, so a query no longer
/// reads `ValueNone` for a cell that an instance covers from elsewhere. Build
/// it once with `Occupancy.scan` and read it per frame.
type Occupancy = {
  Width: int
  Height: int
  /// Anchor index -> the anchor's cell.
  Cells: CellPoint[]
  /// Anchor index -> the anchor's bounding rectangle, in offset space.
  Rects: CellRect[]
  /// Cell index (`x + y * Width`) -> anchor index + 1, or 0 where nothing
  /// covers the cell.
  Owner: int[]
  /// How many covered cells held a value before a span claimed them, so they
  /// draw as part of the anchor instead of on their own.
  Claimed: int
}

module Occupancy =
  /// The identity spans: `One`, `Span(1, 1)`, and `Radius 0` all cover one
  /// cell. A word that declares one of them places a single cell, and needs no
  /// expansion or geometry check.
  val isIdentity: span: InstanceSpan -> bool
  /// How a span reads in a message: `6x4`, `radius 2`, or `one cell`.
  val describe: span: InstanceSpan -> string

  /// Expands every populated cell through `spanOf`, validates the result, and
  /// answers which instance owns each cell. A span claims the cells it covers:
  /// a plain cell inside a span's rectangle is covered rather than reported as
  /// a second instance.
  ///
  /// Fails with a cell-named reason when a span leaves the grid, when two spans
  /// overlap, when a span covers nothing, or when the span shape and the grid
  /// geometry disagree.
  val scan:
    spanOf: ('T -> InstanceSpan) ->
    grid: CellGrid2D<'T> ->
      Result<Occupancy, OccupancyError>

  /// An occupancy where every populated cell owns itself, built without
  /// consulting a span. For a map whose words never span.
  val identity: grid: CellGrid2D<'T> -> Occupancy
  /// The anchor that owns a cell: the cell itself when it is populated and
  /// plain, the covering anchor when a span covers it, `ValueNone` when the
  /// cell is empty or out of range. This is the query every consumer reads.
  val owner: x: int -> y: int -> occupancy: Occupancy -> CellPoint voption
  /// The bounding rectangle of the anchor that owns a cell, in offset space.
  val rectOf: at: CellPoint -> occupancy: Occupancy -> CellRect voption

  /// Calls `action` with the cell and the rectangle of every anchor whose
  /// rectangle intersects the cell-space box. `left`, `top`, `right`, and
  /// `bottom` are inclusive cell coordinates, so an anchor that covers a
  /// window cell from outside it is still reported.
  ///
  /// The walk reads every anchor, so prefer it for maps up to a few thousand
  /// instances and hoist it out of a hot loop otherwise.
  val inline iterInWindow:
    left: int ->
    top: int ->
    right: int ->
    bottom: int ->
    [<InlineIfLambda>] action: (CellPoint -> CellRect -> unit) ->
    occupancy: Occupancy ->
      unit

/// How a stack of layers stands in height. A layer that draws above another
/// needs the height the layers below it reach at each cell, so its columns
/// stand on them instead of replacing them.
module Stack =
  /// For each layer, the height the layers below it reach at each cell, flat at
  /// `x + y * Width`. Layer 0 stands on the plane, so its array is all zeroes.
  ///
  /// `occupancies` and `grids` describe the same layers, bottom first, and a
  /// spanning anchor contributes its height over its whole rectangle. Heights
  /// add, because every layer is a slab of its own.
  ///
  /// `let feet = Stack.feet occupancies grids heightOf` then
  /// `{ cell with Lift = feet[i].[x + y * width] }` per layer.
  val feet:
    occupancies: Occupancy array ->
    grids: CellGrid2D<'T> array ->
    heightOf: ('T -> float32) ->
      float32 array array
