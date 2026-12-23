namespace Mibo.Markup

/// Document resolution: the resolved `Item` tree a front-end's `Node`
/// tree becomes. Layout lives in properties (the style cascade); paint
/// lives in bodies (`Op` data, interpreted at render time — the document
/// text produces no closures of its own beyond one interpreter wrapper
/// per element). Geometry rides the framework's own nouns
/// (`CellPoint`, `CellSize`, `CellRect`, `Align`, `Track`).
module Doc =

  open System
  open System.Collections.Generic
  open System.Collections.Immutable
  open System.Collections.Frozen
  open System.Numerics
  open Mibo.Layout

  /// A per-cell kernel, referenced from a document by name through
  /// `generate`. Gen2 generates 2D cells.
  [<NoComparison>]
  [<Struct>]
  type Kernel<'T> = Gen2 of gen2: (int -> int -> 'T)

  /// A paint statement as data. The interpreter runs it at render time.
  ///
  /// Closed by design — the library owns statement semantics, and every
  /// statement means the same thing in every game. Consumers extend
  /// through elements and words, not through new cases.
  ///
  /// Geometry is box-local: `FillRect` covers a local rect, `Set` places
  /// a local point (or, with `at` absent, places one cell by the two
  /// aligns — the `set c` anchor form), `Border` outlines a local rect
  /// (absent rect: the whole box), `Generate` runs a kernel over a local
  /// rect (absent area: the whole box).
  type Op<'T> =
    | Fill of 'T
    | FillRect of CellRect * 'T
    | Set of at: CellPoint voption * h: Align * v: Align * 'T
    | Border of area: CellRect voption * 'T
    | Rect of edge: 'T * floor: 'T
    | Generate of kernel: string * area: CellRect voption

  /// One element declared by the game: a name, an optional intrinsic
  /// size, and a body of operations. Variations are separate
  /// declarations (six corridor directions are six declarations from one
  /// F# builder); there are no parameters.
  type ElementDecl<'T> = {
    Name: string
    Extent: CellSize voption
    Body: Op<'T>[]
  }

  /// The game's whole say: cell words, kernels, and its element library.
  /// Constructed once, read per build — hence the frozen dictionaries,
  /// the fastest read-side dictionary in the BCL.
  type Surface<'T> = {
    Words: FrozenDictionary<string, 'T>
    Kernels: FrozenDictionary<string, Kernel<'T>>
    Elements: FrozenDictionary<string, ElementDecl<'T>>
    /// Reads how many cells one instance of a cell covers. Absent: every
    /// cell covers one cell.
    Span: ('T -> InstanceSpan) voption
    /// Writes a span a statement states, so `set` can size one instance.
    /// Absent: a statement cannot state a span, and a word keeps the one it
    /// declares.
    WithSpan: ('T -> InstanceSpan -> 'T) voption
  }

  /// How a container places its children: stacked children (default), flow
  /// tracks, or seeded scatter.
  [<Struct>]
  type Pack =
    | Stack
    | Flow
    | Scatter

  /// Merged layout properties. Absent means inherit. Two halves: where
  /// and how big the element itself is inside its parent (Size, At, Col,
  /// Row, Span, Area, PlaceH, PlaceV), and how it places its own children
  /// (Pack, Gap, Pad, Seed). Layout only — paint stays in bodies.
  [<Struct>]
  type Style = {
    Size: CellSize voption // w= h=
    At: CellPoint voption // x= y= — exact placement, skips the pack
    Col: int voption // col=
    Row: int voption // row=
    Span: struct (int * int) voption // colspan= rowspan=
    Area: string voption // area=
    PlaceH: Align voption // hplace=
    PlaceV: Align voption // vplace=
    Pack: Pack voption // pack=
    Gap: CellSize voption // gapx= gapy=
    Pad: int voption // pad=
    Seed: int voption // seed= (Scatter only)
  }

  /// One resolvable element of the document tree: the paint body, the
  /// merged style, and the container's declared tracks and area
  /// template. Carries a paint closure, so it never takes structural
  /// equality.
  [<NoEquality; NoComparison>]
  type Element<'T> = {
    Extent: CellSize voption
    /// The merged ops the resolver built: the declaration's statements
    /// first, the use site's after. The paint closure interprets them, so
    /// a consumer that needs the ops themselves — the emitter telling a
    /// greedy body from an absent one — reads them here.
    Body: Op<'T>[]
    Paint: GridSection2D<'T> -> unit
  }

  /// One resolved item of the document tree. `Name` selects the style
  /// rules; `Element` paints the body; `Cols`, `Rows` and `Areas` are
  /// the container's declared tracks and area template. Carries a paint
  /// closure, so it never takes structural equality.
  [<NoEquality; NoComparison>]
  type Item<'T> = {
    Name: string
    /// The layer this item declares, when it is a `layer` container under
    /// the map. `ValueNone` on every other item: `main` is the map's own
    /// body plus its non-layer children, and it is not an item of its own.
    Layer: string voption
    Element: Element<'T>
    Style: Style
    Cols: Track[]
    Rows: Track[]
    Areas: string[][]
    Children: Item<'T>[]
  }

  /// The positioned half of an error message; XML nodes carry Position
  /// -1 (that front-end tracks no positions), so the message names the
  /// element only.
  val at: src: string * n: Node -> string
  /// Fails when a node states any property name more than once. The
  /// cascade kept the last value and the scalar readers kept the first,
  /// so a repeat says nothing about which one the author meant.
  val noRepeatedProps: src: string * n: Node -> Result<unit, MarkupError>

  /// Reads one whole-number scalar by name first (the XML channel),
  /// then by positional index (the KDL channel).
  val wantInt:
    src: string * n: Node * name: string * i: int -> Result<int, MarkupError>

  /// Reads one word scalar by name first, then by positional index.
  val wantWord:
    src: string * n: Node * name: string * i: int -> Result<string, MarkupError>

  /// Reads one align word — `start`, `center`, `end`, `stretch` — into
  /// its `Align`; anything else is `ValueNone`.
  val axisWord: w: string -> Align voption
  /// The solver's defaults: no size, no placement, no pack, no gap. Every
  /// cascade starts here, so an absent property means "inherit".
  val emptyStyle: Style
  /// The `W` of a size, or 0 when absent — a half-stated `w=`/`h=` pair
  /// merges field-wise, so the missing axis reads 0 ("stretch this axis").
  val inline wOf: v: CellSize voption -> int
  /// The `H` of a size, or 0 when absent.
  val inline hOf: v: CellSize voption -> int
  /// The `X` of a point, or 0 when absent — a half-stated `x=`/`y=` pair
  /// merges field-wise, so the missing axis reads 0.
  val inline xOf: v: CellPoint voption -> int
  /// The `Y` of a point, or 0 when absent.
  val inline yOf: v: CellPoint voption -> int
  /// The horizontal half of a `CellSize` gap pair, or 0 when absent.
  val inline gapXOf: v: CellSize voption -> int
  /// The vertical half of a `CellSize` gap pair, or 0 when absent.
  val inline gapYOf: v: CellSize voption -> int
  /// The column span of a `colspan`/`rowspan` pair, or 1 when absent — a
  /// half-stated span merges field-wise, and one track is the default.
  val inline csOf: v: struct (int * int) voption -> int
  /// The row span of a `colspan`/`rowspan` pair, or 1 when absent.
  val inline rsOf: v: struct (int * int) voption -> int
  /// Field-wise cascade: the patch wins where it states a value.
  val mergeStyle: baseStyle: Style * patch: Style -> Style

  /// Applies one layout property (`w=`, `x=`, `col=`, `pack=`,
  /// `hplace=`, `seed=`, ...) on top of a style. A value of the wrong
  /// shape or an unknown property name is a positioned error.
  val applyProp:
    src: string * n: Node * s: Style * p: Prop -> Result<Style, MarkupError>

  /// Merges a node's inline properties over a base style, in document
  /// order; the first bad property fails with its position. A name
  /// stated twice fails before any of them applies.
  val styleOfProps:
    src: string * n: Node * baseStyle: Style -> Result<Style, MarkupError>

  /// The three list properties a container states for its own children.
  /// They are the container's own channel: they never cascade, and a
  /// `style` rule that states one fails.
  val isListProp: name: string -> bool

  /// Resolves one track list — `cols="1 fixed 3 auto"` — into tracks. A
  /// bare number is a weight, `fixed n` is a fixed size, `auto` sizes to
  /// the children. `Track.Percent` has no token: it carries a fraction
  /// of the container, and no document needs one yet.
  val tracksOf:
    src: string * n: Node * name: string ->
      Result<Track array voption, MarkupError>

  /// Resolves one area template — `areas="road woods; road lake"` — into
  /// its rows of names. Rows split on `;`, names on spaces and tabs. A
  /// row with no name is an authoring slip, not an empty row: it would
  /// shift every row below it in the template.
  val areasOf:
    src: string * n: Node -> Result<string array array voption, MarkupError>

  /// Whether the node kind is a paint statement (`fill`, `fillRect`,
  /// `set`, `border`, `rect`, `generate`). Everything else in a body is
  /// a child container or a declaration node.
  val isOpKind: kind: string -> bool
  /// Node kinds the vocabulary owns. A template or a surface element
  /// under one of these names would be unreachable, or would take over a
  /// container the resolver builds itself. `plot` and `grid` are not
  /// here: a template or a surface element of that name gives the
  /// built-in container its own body. Frozen: public but unmodifiable.
  val reservedNames: FrozenSet<string>

  /// A statement reads its arguments by name: a property is a named slot
  /// (`rect edge=stone`), a positional argument fills the next slot in
  /// order. Leftovers of either kind are errors.
  val resolveOp:
    surface: Surface<'T> * src: string * n: Node -> Result<Op<'T>, MarkupError>

  /// Runs one statement's paint into `box`.
  val interpret:
    surface: Surface<'T> * box: GridSection2D<'T> * op: Op<'T> -> unit

  /// Derives an element's extent from its body's own geometry: each
  /// statement contributes its furthest cell, and any box-relative
  /// statement (a whole-box fill, border, or generate) marks the body
  /// greedy — its size is whatever the container assigns. A `set` that
  /// places a spanning word contributes the whole instance, so an element
  /// reserves the cells its instance covers. Pure arithmetic over the `Op`
  /// data: no grid, no allocation. This is the measurement the emitter
  /// path uses; a `ValueNone` result means "greedy, stretch".
  val measureOps: surface: Surface<'T> -> body: Op<'T> array -> CellSize voption

  /// The one closure per element: the body as data, interpreted at
  /// render time. The text produces nothing else that runs. The extent
  /// states a declared size; when none is declared, `measureOps`
  /// derives it from the body's own geometry (no allocation), so the
  /// emitter never needs the scratch-grid measure.
  val paintOf:
    surface: Surface<'T> * extent: CellSize voption * body: Op<'T> array ->
      Element<'T>

  /// Scratch-grid run, then a scan for the covered area — the general
  /// measurement for bodies the op pass cannot see (game-declared
  /// elements with custom paint). `available` bounds the scratch grid,
  /// so greedy bodies report the available size, not an unbounded one.
  /// The resolver's op-derived extents cover the document path; this
  /// runs only for `Element<'T>` values a game builds by hand.
  val measure: element: Element<'T> * available: CellSize -> CellSize

  /// `repeat n` duplicates its children, nested repeats included. The
  /// count is read by name (`count=`) or positionally. Two caps hold, a
  /// per-`repeat` count cap and a 100000-node cap on the expansion's
  /// total output — nested repeats multiply, so `repeat 100000 {
  /// repeat 100000 { x } }` fails on the running total instead of
  /// looping until memory stops. Returns an array; every consumer
  /// iterates.
  val expandNodes:
    src: string * nodes: ImmutableArray<Node> -> Result<Node array, MarkupError>

  /// Collects `element name { ... }` templates from the whole tree. The
  /// definition's `w=`/`h=` state its extent; other properties are
  /// errors. The body resolves like any statement list.
  val collectTemplates:
    surface: Surface<'T> * src: string * roots: ImmutableArray<Node> ->
      Result<Dictionary<string, ElementDecl<'T>>, MarkupError>

  /// Collects `style name ...` rules — the name by word argument (KDL)
  /// or by the `name` property (XML). Later rules win per property; a
  /// bad property fails the build with its position. Like the template
  /// collector, a declaration is a leaf: rules do not nest.
  ///
  /// The `name` property names the rule; it is a key, not a style, so it
  /// is dropped before the properties are applied. A KDL rule states its
  /// name as a word argument and never carries the property.
  val collectStyles:
    src: string * roots: ImmutableArray<Node> ->
      Result<Dictionary<string, Style>, MarkupError>

  /// Reads a layer container's single name: a word argument in KDL
  /// (`layer ground { ... }`), the `name` property in XML
  /// (`<layer name="ground">`). A layer carries nothing else, so any
  /// other argument or property fails with its position.
  val layerNameOf: src: string * n: Node -> Result<string, MarkupError>

  /// Resolves one container node into an `Item`: expands repeats,
  /// cascades the style (rule sheet, then inline props), splits the
  /// children into paint statements (this element's body), track and
  /// area directives, and child containers. Declarations (`element`,
  /// `style`) are leaves here — their collectors ran first. A `layer`
  /// child is legal only under the map root; it resolves under the
  /// literal name `layer` and the item is stamped with the layer's own
  /// name.
  val resolveContainer:
    surface: Surface<'T> *
    src: string *
    templates: Dictionary<string, ElementDecl<'T>> *
    styles: Dictionary<string, Style> *
    name: string *
    n: Node ->
      Result<Item<'T>, MarkupError>

  /// Locates the document's map container. Its dimensions ride
  /// positional args (`map 36 20`) or the `w=`/`h=` properties
  /// (`map w="36" h="20"`).
  val findMapNode: nodes: ImmutableArray<Node> -> Node voption
  /// Reads and validates the map node's dimensions: `w=`/`h=` properties
  /// (the XML channel), positional args (the KDL channel), or one of
  /// each. A named dimension claims its slot, so `map 36 h=20` reads 36
  /// across and 20 down instead of failing on a mixed document. A
  /// doubled dimension, leftover args, and zero or negative dimensions
  /// fail with a position.
  val dimsOf: src: string * n: Node -> Result<CellSize, MarkupError>
  /// Game-declared element bodies never pass through statement
  /// resolution, so their kernel references and their area words get
  /// checked here: a typo, or a spanning word that an area statement
  /// cannot place, must fail the build rather than vanish at render.
  val validateSurface: surface: Surface<'T> -> Result<unit, MarkupError>

  /// Templates expand, words resolve, style merges. Errors carry line
  /// and column when the front-end tracks positions (`Markup.where`
  /// turns each node's offset into them; XML nodes carry no positions,
  /// so their errors name the element).
  ///
  /// Cascade: solver defaults, then document `style` rules in order,
  /// then inline properties. `map` is the root container (its `w=`/`h=`
  /// dimensions are validated here); `element` nodes define templates
  /// (name as first argument or `name` property); `repeat n` duplicates
  /// its children; the `cols`, `rows` and `areas` properties of a
  /// container declare its tracks and named areas, and a `style` rule
  /// cannot state one. Declared `cols`/`rows` imply `pack=flow`. `plot`
  /// is the built-in anonymous container: empty
  /// body, exact box. `layer` is the map's layer container: one name and
  /// nothing else, resolved under the literal name `layer` and reported
  /// under its own (`Item.Layer`). Every root is the map or a
  /// declaration: a stray root node would be dropped without a word, so
  /// it fails the build.
  val resolve:
    surface: Surface<'T> ->
    src: string ->
    roots: ImmutableArray<Node> ->
      Result<Item<'T> array, MarkupError>
