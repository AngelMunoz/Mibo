namespace Mibo.Layout

open System
open System.Collections.Generic
open Mibo.Elmish

/// Resolved rectangle of a placed element, in grid cells.
[<Struct>]
type CellRect = { X: int; Y: int; W: int; H: int }

/// A cell coordinate: x across, y down. The named pair the paint styles
/// take where bare x/y ints could be transposed.
[<Struct>]
type CellPoint = { X: int; Y: int }

/// Landmarks collected while a level lays out: named element rectangles,
/// tag groups of rectangles, and per-cell tag bit grids for fast walking
/// queries. Tags are opaque strings; the engine stores and queries them,
/// the game defines what they mean.
type Landmarks = {
  Width: int
  Height: int
  /// Resolved rectangle of every `Stamp.named` element (unique; a duplicate
  /// name throws).
  Named: Dictionary<string, CellRect>
  /// Rectangles grouped by tag, one entry per `Stamp.tagged` element,
  /// most recent first.
  Tagged: Dictionary<string, CellRect list>
  /// One flat bit grid per tag (`x + y * Width`); filled by tagged areas and
  /// by `Flow.scanTiles`.
  Cells: Dictionary<string, bool[]>
}

module Landmarks =
  /// Marks every cell of the grid that carries one of the tags returned by
  /// `extract` for its content. This derives the per-cell bit grids from the
  /// painted tiles, so cell-true regions (noise-carved woods, scattered
  /// chests) answer walking queries without the engine knowing the tags.
  val scanTiles:
    extract: (int -> int -> 'T -> string seq) ->
    grid: CellGrid2D<'T> ->
    landmarks: Landmarks ->
      Landmarks

/// Paint signature of a stamp. The landmark registry is filled while the
/// level lays out; ad-hoc paints pass ValueNone.
type StampPaint<'T> = GridSection2D<'T> -> Landmarks voption -> unit
/// A box style: paints the whole area of the element it is applied to,
/// relative to that area. Box styles never take coordinates; they combine in
/// `Stamp.box` and `Flow.canvas` (`Flow.fill`, `Flow.border`, `Flow.noise`, ...).
type BoxStyle<'T> = GridSection2D<'T> -> unit

/// Alignment of children relative to the container. Used on the cross axis
/// (`FlowOpts.Align`) and the main axis (`FlowOpts.Justify`). `Stretch`
/// behaves as `Start` when used as `Justify`.
[<Struct>]
type Align =
  | Start
  | Center
  | End
  | Stretch

/// A single track of a `Flow.grid` template. `Fixed` tracks take literal
/// cells; `Auto` tracks size to the largest footprint of their span-1
/// places at construction (a context-sized place reports no footprint, so
/// it contributes nothing), and a place that spans several tracks shares
/// its footprint over the `Auto` tracks it covers; `Weight` tracks (`fr`)
/// share the space left after `Fixed`, `Auto` and `Percent` tracks;
/// `Percent` is a fraction of the assigned container length.
[<Struct>]
type Track =
  | Fixed of length: int
  | Auto
  | Weight of share: float32
  | Percent of fraction: float32

/// Edge anchoring flags for `Flow.dock`. Combine with `|||`, for example
/// `Dock.Top ||| Dock.CenterX`. When opposite edges are set the top/left edge
/// wins; `Stretch` wins over the edge flags of its axis. A zero footprint
/// dimension stretches on its axis, with or without the `Stretch` flag.
[<Flags>]
type Dock =
  | None = 0
  | Top = 1
  | Bottom = 2
  | Left = 4
  | Right = 8
  | CenterX = 16
  | CenterY = 32
  | StretchX = 64
  | StretchY = 128

/// A sized, composable element for the Flow layout DSL. `W`/`H` are the
/// element footprint in cells; `Paint` draws into a section of that
/// footprint. `Tags` are opaque strings recorded into the landmark registry
/// with the element's resolved rectangle. Holds a function value, so it
/// never uses structural equality.
[<Struct; NoEquality; NoComparison>]
type Stamp<'T> = {
  W: int
  H: int
  Expand: int
  Name: string voption
  Tags: string list
  Paint: StampPaint<'T>
}

/// Options for `Flow.row` and `Flow.column` containers.
[<Struct>]
type FlowOpts = {
  /// Empty cells inserted between children on the main axis.
  Gap: int
  /// Cross-axis alignment of children inside the container.
  Align: Align
  /// Main-axis distribution of the children of each line.
  Justify: Align
  /// Wrap children onto new lines when they exceed the container length.
  Wrap: bool
} with

  /// Default options: no gap, start alignment, no wrap.
  static member Default: FlowOpts

/// Where a `Flow.grid` place mounts: a named template area, or an explicit
/// cell slot — the column and row track indices it starts at, with spans.
/// Slots may overlap; paint order is `Places` order, later places on top.
[<Struct>]
type Place =
  | Area of name: string
  | Slot of col: int * row: int * colspan: int * rowspan: int

/// Options and content for `Flow.grid`: track sizes, the area template, the
/// gap between tracks, and the stamps placed into named areas or explicit
/// slots. Every area name in `Places` must match a template area; every
/// slot must fit inside the declared tracks.
type GridOpts<'T> = {
  /// Column tracks; `Fixed` and `Auto` tracks count toward the intrinsic
  /// footprint.
  Cols: Track[]
  /// Row tracks; `Fixed` and `Auto` tracks count toward the intrinsic
  /// footprint.
  Rows: Track[]
  /// Empty cells between tracks.
  Gap: int
  /// Grid-area template strings (`"main main side"` spans columns, `.` is
  /// an empty cell).
  Areas: string[]
  /// Stamps placed into the grid, by named area or by explicit slot.
  Places: struct (Place * Stamp<'T>)[]
}

/// A midpoint circle spec: the center, the radius, and whether the
/// interior spans.
[<Struct>]
type CircleSpec = {
  Center: CellPoint
  Radius: int
  Filled: bool
}

/// A seeded scatter spec: how many cells to pick, and the generator seed.
[<Struct>]
type ScatterSpec = { Count: int; Seed: int }

/// A scattered-line spec: the segment to scatter along, how many cells to
/// pick, and the generator seed.
[<Struct>]
type ScatterLineSpec = {
  From: CellPoint
  To: CellPoint
  Count: int
  Seed: int
}

/// A probabilistic rewrite spec: the chance any matching cell changes, and
/// the generator seed.
[<Struct>]
type WeatherSpec = { Probability: float32; Seed: int }

/// Per-side inset amounts, in cells.
[<Struct>]
type InsetSpec = {
  Left: int
  Top: int
  Right: int
  Bottom: int
} with

  /// No inset on any side.
  static member Zero: InsetSpec

/// A dock spec: where the element anchors (`Anchor`, combining `Dock`
/// values with `|||`, for example `Dock.Top ||| Dock.CenterX`), the per-side
/// inset from the container edges in cells, and the element to dock.
[<NoComparison>]
[<Struct>]
type DockSpec<'T> = {
  Anchor: Dock
  Inset: InsetSpec
  Stamp: Stamp<'T>
}

module internal FlowImpl =
  val inline rectOf: s: GridSection2D<'T> -> CellRect

  /// Resolves the docked rectangle for `footprint` inside `bounds` with the
  /// given anchor flags and per-side inset. A zero footprint dimension
  /// stretches over its axis (from the left/top inset to the opposite
  /// inset); `StretchX`/`StretchY` also stretch a nonzero footprint.
  val dockRect:
    flags: Dock ->
    inset: InsetSpec ->
    bounds: CellRect ->
    footprint: CellRect ->
      CellRect

  /// Records one placed element under its name (unique; a duplicate name
  /// throws) and under each of its tags (additive), rasterizing the
  /// rectangle into the per-tag cell bit grids.
  val recordLandmarks:
    registry: Landmarks voption -> stamp: Stamp<'T> -> r: CellRect -> unit

  /// Paints a child into `r`, skipping it when it lies fully outside the
  /// parent. The child section is the intersection of `r` with the parent,
  /// so a stamp whose origin sits before the parent's edge clips at that
  /// edge instead of writing outside the grid; ops that respect section
  /// bounds (fill/border/checker/...) clamp at the parent's right/bottom
  /// edge. Landmarks record the same intersection, so reported rects never
  /// describe cells that nothing painted.
  val paintChild:
    parent: GridSection2D<'T> ->
    r: CellRect ->
    registry: Landmarks voption ->
    stamp: Stamp<'T> ->
      unit

  /// Rejects an element that asks for main-axis expansion in a container
  /// that ignores it: the request fails at construction instead of
  /// silently doing nothing.
  val checkNoExpand:
    container: string -> arg: string -> stamp: Stamp<'T> -> unit

  val checkNoExpandAll:
    container: string -> arg: string -> stamps: Stamp<'T> seq -> unit

  /// Rejects a sized element in a stacking container: its children are
  /// full-bleed, so a nonzero footprint would silently stretch over the
  /// whole assigned area instead of failing. The request fails at
  /// construction.
  val checkChild: container: string -> arg: string -> stamp: Stamp<'T> -> unit

  val checkChildAll:
    container: string -> arg: string -> stamps: Stamp<'T> seq -> unit

  /// A deterministic permutation of `0..n-1`: xorshift seeded from `seed`,
  /// Fisher-Yates over the identity. No BCL RNG, so the sequence cannot
  /// drift across runtimes. A zero state would freeze the xorshift, so
  /// the one seed that mixes to zero re-mixes once.
  val permutation: seed: int -> n: int -> int array

  /// Places sized children at seeded, non-overlapping origins of `bounds`:
  /// candidate origins are the cells of `bounds` visited in the order of a
  /// seeded permutation, children place in array order, and each takes the
  /// first origin where its size fits without overlapping an earlier one.
  /// A child with no fitting origin fails the build naming the child when
  /// it is named. The overlap scan is linear in the placed count: typical
  /// level scatters place a handful of elements, and this runs once at
  /// build time — swap in an occupancy bitmap if huge dense scatters ever
  /// show up in a profile.
  val scatterRects:
    seed: int -> bounds: CellRect -> stamps: Stamp<'T> array -> CellRect array

[<RequireQualifiedAccess>]
module Stamp =
  /// Creates a leaf element with a fixed cell footprint.
  val create:
    w: int -> h: int -> paint: (GridSection2D<'T> -> unit) -> Stamp<'T>

  /// Wraps an existing section-transforming stamp (any `Layout.*` pipeline)
  /// as a sized element. The wrapped stamp still paints with local coordinates.
  val sized:
    w: int ->
    h: int ->
    paint: (GridSection2D<'T> -> GridSection2D<'T>) ->
      Stamp<'T>

  /// A sized box painted by a list of box styles (`Flow.fill`, `Flow.border`,
  /// `Flow.noise`, ...). The size is stated once, here; styles and containers
  /// never need coordinates. For a context-sized box (grid areas, docked
  /// rectangles, expanded slots) use `Flow.canvas`.
  val box: w: int -> h: int -> styles: BoxStyle<'T> list -> Stamp<'T>
  /// Empty element that paints nothing.
  val empty: unit -> Stamp<'T>
  /// Names an element so `Flow.run` reports its resolved rectangle. Names
  /// must be unique: a duplicate name throws at build time.
  val named: name: string -> stamp: Stamp<'T> -> Stamp<'T>
  /// Tags an element so `Flow.run` groups its resolved rectangle under each
  /// tag and marks the covered cells in the per-tag bit grids. Tags are
  /// opaque to the engine; the game defines what they mean. Multiple
  /// elements can share a tag, and one element can carry several.
  val tagged: tags: string list -> stamp: Stamp<'T> -> Stamp<'T>
  /// Marks an element to share the leftover main-axis space of its container
  /// with weight 1. Expanded elements split the leftover space by weight.
  /// Only `Flow.row` and `Flow.column` act on `Expand`; other containers
  /// throw when a direct child carries it. Combinators (`beside`, `above`,
  /// `overlay`, `inset`, `offset`, `repeat`) throw when the wrapped element
  /// carries it; apply `expand` to the composite instead.
  val expand: stamp: Stamp<'T> -> Stamp<'T>
  /// Like `expand` but with an explicit share weight.
  val expandWeight: weight: int -> stamp: Stamp<'T> -> Stamp<'T>
  /// Places `second` right of `first`. Size is the sum of widths and the
  /// larger of the two heights.
  val beside: first: Stamp<'T> -> second: Stamp<'T> -> Stamp<'T>
  /// Stacks `bottom` under `top`. Size is the larger of the two widths and
  /// the sum of heights.
  val above: top: Stamp<'T> -> bottom: Stamp<'T> -> Stamp<'T>
  /// Draws both elements over the full area of the container, `second` on
  /// top. Both elements are full-bleed stack children (`canvas`, `docked`,
  /// `at`, `strip`, `stretch`), so a sized element throws at construction — it
  /// would silently paint the whole area. The footprint is zero: the
  /// composite is context-sized.
  val overlay: first: Stamp<'T> -> second: Stamp<'T> -> Stamp<'T>
  /// Shrinks the paint area of `stamp` by explicit per-side amounts.
  val insetEx: inset: InsetSpec -> stamp: Stamp<'T> -> Stamp<'T>
  /// Shrinks the paint area of `stamp` by `n` cells on all sides and grows
  /// the footprint to `stamp + 2n`. The gutter stays empty.
  val inset: n: int -> stamp: Stamp<'T> -> Stamp<'T>
  /// Shifts the paint position of `stamp` by a signed offset. The footprint
  /// grows to cover both the original and the shifted area. Negative offsets
  /// shift within the enlarged footprint and clamp at the container edge.
  val offset: dx: int -> dy: int -> stamp: Stamp<'T> -> Stamp<'T>
  /// Repeats `stamp` `count` times, side by side with no gap.
  val repeat: count: int -> stamp: Stamp<'T> -> Stamp<'T>

/// Build-time level authoring: stamps, box styles, containers, and landmark
/// recording all run when the level builds (`Flow.run`/`Flow.build`), never
/// per frame. Build once, then keep per-frame queries on `Flow.isTag`, or
/// hoist the lookup with `Flow.tryTagGrid`.
///
/// Hex grids author identically: build the grid with
/// `CellGrid2D.createHex` and run the same document. Authoring is
/// cell-space, so geometry affects world positions and spatial queries
/// only; reported rectangles are offset-space bounding boxes.
[<RequireQualifiedAccess>]
module Flow =
  /// Lays children out left to right and computes the container footprint.
  /// Fixed children keep their width; expanded children keep their width and
  /// split the leftover width of the assigned area by weight.
  val row: opts: FlowOpts -> children: Stamp<'T> seq -> Stamp<'T>
  /// Lays children out top to bottom. Same rules as `row` with the axes
  /// swapped.
  val column: opts: FlowOpts -> children: Stamp<'T> seq -> Stamp<'T>
  /// Fills the whole box with one content.
  val inline fill: content: 'T -> section: GridSection2D<'T> -> unit

  /// Fills a sub-rectangle of the box with one content, in box-local
  /// coordinates — the local-area counterpart of `fill` for rooms, roads,
  /// and platforms inside a bigger element.
  val inline fillRect:
    area: CellRect -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Outlines the box with one content.
  val inline border: content: 'T -> section: GridSection2D<'T> -> unit

  /// Fills the box, then outlines it.
  val inline rect:
    borderContent: 'T -> fillContent: 'T -> section: GridSection2D<'T> -> unit

  /// Puts one content on the four corners of the box.
  val inline corners: content: 'T -> section: GridSection2D<'T> -> unit
  /// Checkerboards the box between two contents.
  val inline checker: odd: 'T -> even: 'T -> section: GridSection2D<'T> -> unit

  /// Scatters the spec's `Count` cells of one content over the box
  /// (seeded).
  val inline noise:
    spec: ScatterSpec -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Generates the box cell by cell; the callback receives local coordinates
  /// (x across the box, y down the box).
  val inline texture:
    generator: (int -> int -> 'T) -> section: GridSection2D<'T> -> unit

  /// Replaces every occurrence of one content with another, box-wide.
  val inline replace:
    oldContent: 'T -> newContent: 'T -> section: GridSection2D<'T> -> unit
      when 'T: equality

  /// Replaces content box-wide with the spec's `Probability` (seeded) —
  /// weathering.
  val inline weather:
    spec: WeatherSpec ->
    oldContent: 'T ->
    newContent: 'T ->
    section: GridSection2D<'T> ->
      unit
      when 'T: equality

  /// Stamps a small paint pipeline the spec's `Count` times at random spots
  /// in the box (seeded) — rock clusters, puddles, rubble. The pipeline
  /// receives a section whose offset is the chosen cell and whose extent
  /// runs to the box's bottom-right corner, so paint relative to the
  /// section origin.
  val inline clumps:
    spec: ScatterSpec ->
    paint: (GridSection2D<'T> -> GridSection2D<'T>) ->
    section: GridSection2D<'T> ->
      unit

  /// Scatters the spec's `Count` cells of generated content over the box
  /// (seeded); the callback receives the cell coordinates (x across the
  /// box, y down the box) and returns the content. The sparse counterpart
  /// of `texture` — prop variety picked per scattered cell.
  val inline noiseBy:
    spec: ScatterSpec ->
    generator: (int -> int -> 'T) ->
    section: GridSection2D<'T> ->
      unit

  /// Paints one cell at a local coordinate — the content atom.
  val inline cell:
    at: CellPoint -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Paints a horizontal run of `count` cells from the box origin —
  /// `background-repeat: repeat-x`.
  val inline repeatX:
    count: int -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Paints a vertical run of `count` cells from the box origin —
  /// `background-repeat: repeat-y`.
  val inline repeatY:
    count: int -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Paints a Bresenham line between two local points — roads, pipes,
  /// fences.
  val inline line:
    start: CellPoint ->
    finish: CellPoint ->
    content: 'T ->
    section: GridSection2D<'T> ->
      unit

  /// Paints a midpoint circle from the spec; `Filled` spans the interior.
  /// Circle semantics are pixel-space; hex-true rings come from
  /// `Hex2DSpatial.ring`.
  val inline circle:
    spec: CircleSpec -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Paints a polygon from local vertices — `clip-path: polygon()`.
  /// `filled` spans the interior.
  val inline polygon:
    points: struct (int * int) array ->
    filled: bool ->
    content: 'T ->
    section: GridSection2D<'T> ->
      unit

  /// Scatters the spec's `Count` cells along the box border (seeded) — a
  /// weathered edge, crumbling ramparts, asteroid fringes.
  val inline scatterBorder:
    spec: ScatterSpec -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Scatters the spec's `Count` cells along the line between its `From`
  /// and `To` points (seeded) — a broken road, a dotted route.
  val inline scatterLine:
    spec: ScatterLineSpec -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Paints alternating cells along the box border.
  val inline checkerBorder:
    odd: 'T -> even: 'T -> section: GridSection2D<'T> -> unit

  /// Erases the whole box.
  val inline clear: unit -> section: GridSection2D<'T> -> unit

  /// Sets one cell only when it is still empty — the `:empty` selector.
  /// Later styles still paint over it.
  val inline setIfEmpty:
    at: CellPoint -> content: 'T -> section: GridSection2D<'T> -> unit

  /// Rewrites the existing cells of the box through `mapping` — a derive
  /// pass after other styles.
  val inline map: mapping: ('T -> 'T) -> section: GridSection2D<'T> -> unit
  /// A context-sized box of styles: paints whatever area its container
  /// assigns to it — a grid area, an overlay child, a docked rectangle, an
  /// expanded slot. It has no intrinsic footprint; a zero dimension always
  /// means "stretch on that axis".
  val canvas: styles: BoxStyle<'T> list -> Stamp<'T>
  /// A single-cell prop: one content, one cell. The workhorse of clutter.
  val prop: content: 'T -> Stamp<'T>
  /// Marks an element to share the leftover main-axis space of its container
  /// (flex-grow). Alias for `Stamp.expand`, so level documents can stay on
  /// `Flow.*`. Only `row`/`column` honor it; containers and combinators
  /// reject it.
  val expand: stamp: Stamp<'T> -> Stamp<'T>
  /// A CSS-grid-like container. Tracks size the columns and rows: `Fixed`
  /// tracks take literal cells, `Auto` tracks size to the largest footprint
  /// of their span-1 places (a spanning place shares its footprint over the
  /// `Auto` tracks in its span), `Weight` tracks share the leftover length
  /// of the assigned area, `Percent` tracks take a fraction of it. `Areas`
  /// uses CSS grid-area strings (`"main main side"` spans columns, `.` is
  /// an empty cell). Places mount by named template area or by explicit
  /// slot; slots may overlap, and paint order is `Places` order, later
  /// places on top:
  ///
  /// `grid { Cols = [| Fixed 20; Weight 1f |]; Rows = [| Fixed 6 |]; Gap = 1; Areas = [| "map side" |]; Places = [| struct (Area "map", dungeon) |] }`
  val grid: opts: GridOpts<'T> -> Stamp<'T>

  /// Paints the spec's `Stamp` into a docked rectangle of `section`. The
  /// spec's `Anchor` says where (`Dock.Top ||| Dock.CenterX` and so on);
  /// `Inset` distances the element from the container's edges, per side.
  /// `StretchX`/`StretchY` span the section minus the insets of their two
  /// edges, and a zero footprint dimension stretches on its axis without
  /// them. Returns `section` for pipeline chaining. Records no positions;
  /// `Flow.docked` is the level-document form that reports its rectangle.
  val dock:
    spec: DockSpec<'T> -> section: GridSection2D<'T> -> GridSection2D<'T>

  /// A docked element for composition: paints the spec's `Stamp` into a
  /// docked rectangle of whatever container it mounts into and occupies no
  /// flow space (zero footprint). The spec's `Anchor` says where
  /// (`Dock.Top ||| Dock.CenterX` and so on); `Inset` distances the element
  /// from the container's edges, per side. `StretchX`/`StretchY` span the
  /// container minus the insets of their two edges, and a zero footprint
  /// dimension of the wrapped stamp stretches on its axis without them. Pair
  /// with `overlay` to place docks over a base layout. Name the stamped
  /// element to report its docked rectangle.
  val docked: spec: DockSpec<'T> -> Stamp<'T>
  /// Places `stamp` at an exact offset of its container: the top-left sits
  /// `x` cells from the left edge and `y` cells from the top edge. Exact
  /// placement occupies no flow space (zero footprint), so it mounts inside
  /// `overlay` children and grid areas like `docked` does; a zero dimension of
  /// the wrapped stamp stretches on its axis from that origin to the
  /// container's far edge. Negative offsets clamp at 0. Name the stamped
  /// element to report its rectangle.
  val at: x: int -> y: int -> stamp: Stamp<'T> -> Stamp<'T>
  /// A full-bleed child that stretches its stamp over the whole assigned
  /// area of the container — the sanctioned way to mount a sized layout as
  /// an `overlay`/`group` child. Zero footprint, so it joins any full-bleed
  /// container; a zero dimension of the wrapped stamp means the same thing
  /// it always does. Name the wrapped element to report the stretched
  /// rectangle.
  val stretch: stamp: Stamp<'T> -> Stamp<'T>

  /// A full-length strip docked to one edge (`Dock.Top`, `Dock.Bottom`,
  /// `Dock.Left` or `Dock.Right`) with the given thickness in cells:
  /// `strip Dock.Bottom 1 [ fill Sand ]` is a full-width, one-cell-tall bar
  /// on the bottom edge. Occupies no flow space; pair with `overlay`.
  val strip:
    side: Dock -> thickness: int -> styles: BoxStyle<'T> list -> Stamp<'T>

  /// Stacks children over the full area of the container, later children
  /// paint over earlier ones. Children are full-bleed — `canvas`,
  /// `docked`, `at`, `strip`, `stretch` — so a sized child throws at
  /// construction: it would silently paint the whole assigned area. Place
  /// fixed-footprint children with `at`/`docked`, stretch a sized layout
  /// with `stretch`, or use a footprint-honoring container
  /// (`grid`/`row`/`column`). Every legal child is zero-footprint, so the
  /// composite is context-sized (zero footprint).
  val overlay: children: Stamp<'T> seq -> Stamp<'T>
  /// Scatters sized children over the assigned area at seeded,
  /// non-overlapping origins — prop clusters, debris fields, spawn rings.
  /// Candidate origins are the container's cells in the order of a seeded
  /// permutation (a fixed xorshift shuffle — the placement cannot drift
  /// across .NET versions, unlike the BCL random generator behind the
  /// paint-side scatter styles); children place in the given order and
  /// each takes the first origin where its footprint fits without
  /// overlapping an earlier one. The same seed and the same container
  /// build the same level every run. A child that fits nowhere fails the
  /// build naming the child when it is named. The footprint is the
  /// largest child's, so give it a sized region — a grid area,
  /// `Flow.stretch` over a `group`, or a stretched dock; a child with a
  /// zero axis (a context-sized child, or any element sized `0` on one
  /// side) places as one cell on that axis, and `expand` children
  /// throw.
  val scatter: seed: int -> children: Stamp<'T> seq -> Stamp<'T>
  /// A fixed-size group that lays its children out over its own area with
  /// overlay rules: each child paints into the group's box and later children
  /// paint on top. Children are full-bleed — `canvas`, `docked`,
  /// `at`, `strip`, `stretch` — so a sized child throws at construction:
  /// it would silently paint the whole box. The size is stated once,
  /// here; `canvas` children fill the box, `docked`/`at` children anchor
  /// within it, and `stretch` stretches a sized layout over it.
  val group: w: int -> h: int -> children: Stamp<'T> list -> Stamp<'T>
  /// Paints a stamp with its top-left at the section origin and returns the
  /// section, for use in existing `Layout.*` pipelines. Records no positions.
  val paint: stamp: Stamp<'T> -> section: GridSection2D<'T> -> GridSection2D<'T>

  /// Lays a stamp out over the whole grid and returns the grid together with
  /// its landmarks: the resolved rectangles of named elements, tag groups,
  /// and per-cell tag bit grids:
  ///
  /// `let struct (level, placed) = grid |> Flow.run levelBody`
  val run:
    stamp: Stamp<'T> ->
    grid: CellGrid2D<'T> ->
      struct (CellGrid2D<'T> * Landmarks)

  /// `run` and `Landmarks.scanTiles` in one call: lays `stamp` out over the
  /// grid, then derives the per-cell tag bit grids from the painted tiles
  /// through `extract` (x, y, content -> tags). Use it when tiles carry
  /// meaning the simulation should query:
  ///
  /// `let struct (level, marks) = grid |> Flow.build tileTags levelBody`
  val build:
    extract: (int -> int -> 'T -> string seq) ->
    stamp: Stamp<'T> ->
    grid: CellGrid2D<'T> ->
      struct (CellGrid2D<'T> * Landmarks)

  /// Paints each stamp into its own grid, in order — the plural of `run`.
  /// The caller creates and owns the grids; a layer is an array position,
  /// stamp i paints grid i, bottom first. Each layer gets its own landmarks
  /// registry, so element names are unique per layer and may repeat across
  /// layers. Hex grids work unchanged: painting is cell-space.
  ///
  /// Throws ArgumentException when the arrays differ in length, when a
  /// stamp carries `Expand` (as `run` does), or when the grids differ in
  /// width or height. Every stamp and every grid is checked before any
  /// grid is painted.
  ///
  /// `let layers = grids |> Flow.runLayers stamps`
  val runLayers:
    stamps: Stamp<'T> array ->
    grids: CellGrid2D<'T> array ->
      struct (CellGrid2D<'T> * Landmarks) array

  /// `runLayers` and `Landmarks.scanTiles` per layer — the plural of
  /// `build`: every layer derives its per-cell tag bit grids from its own
  /// painted tiles through `extract` (x, y, content -> tags).
  val buildLayers:
    extract: (int -> int -> 'T -> string seq) ->
    stamps: Stamp<'T> array ->
    grids: CellGrid2D<'T> array ->
      struct (CellGrid2D<'T> * Landmarks) array

  /// Looks up the resolved rectangle of a named element.
  val inline tryPosition:
    name: string -> landmarks: Landmarks -> CellRect voption

  /// Returns every rectangle recorded under a tag, most recent first.
  /// Build-time/occasional queries; the per-cell hot path is `Flow.isTag`.
  val inline taggedRects: tag: string -> landmarks: Landmarks -> CellRect list

  /// The raw per-cell bit grid of `tag` (`x + y * landmarks.Width`), for hot
  /// loops: hoist the lookup out of the loop and read the array per cell.
  /// `ValueNone` when no cell carries the tag. Out of range indices are
  /// never tagged, so bounds checks stay with the caller.
  val inline tryTagGrid:
    tag: string -> landmarks: Landmarks -> bool array voption

  /// Per-cell walking query: is the cell covered by an element tagged
  /// `tag` (or marked with it in the tiles via `Flow.scanTiles`)? Out of
  /// range cells are never tagged. One dictionary lookup and one array
  /// read, no allocation — `CellPoint` is a struct; hoist the lookup with
  /// `Flow.tryTagGrid` in tight loops.
  val isTag: tag: string -> at: CellPoint -> landmarks: Landmarks -> bool
  /// A non-painting landmark: records `tags` over the element's whole
  /// rectangle. Equivalent to a tagless `Stamp.box`, so it lays out like any
  /// other child (fixed footprint in a grid area, `expand` in a row, ...).
  /// Place it through containers that honor footprints (grid areas,
  /// row/column); inside `overlay`/`group` children, dock it.
  val region: tags: string list -> w: int -> h: int -> Stamp<'T>
