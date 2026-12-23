namespace Mibo.Markup

open System
open System.Collections.Immutable
open Mibo.Layout

/// The parser's token union. What a front-end hands over before any
/// statement names the expected type. Consumed once, during resolution —
/// never stored past it.
///
/// Three cases, by design: a number token, a decimal token, and a word
/// (a bare identifier, a quoted string, or `true`/`false`). There is no
/// arithmetic case (the resolver computes; the text never does) and no
/// parameter case (sizes come from properties).
///
/// Not a struct union by language rule: a multi-case struct union needs
/// one shared field type, and `Word` carries a string. Args live only
/// at parse and resolve time (never per frame), so the allocations do
/// not reach a hot path.
type Arg =
  | Number of int
  | Decimal of float
  | Word of string

/// One `name=value` property: the layout channel of a node. `w=6`,
/// `place="center"`, `pack="flow"` — in XML terms, an attribute.
[<Struct>]
type Prop = { Name: string; Value: Arg }

/// A cell-space extent: width across, height down. The document model's
/// named pair for element sizes (`w=`/`h=`, extents, per-axis gaps) —
/// the counterpart of `Mibo.Layout.CellPoint`/`CellRect`, which carry
/// points and rectangles.
[<Struct>]
type CellSize = { W: int; H: int }

/// One markup node: `kind args? props? { children }?`. `Position` is the
/// character offset of the node's first token when the front-end tracks
/// positions (KDL), or `-1` when it does not (XML) — resolution errors
/// then name the element instead of pointing at a line. `Label` carries
/// a template definition's name.
[<Struct>]
type Node = {
  Kind: string
  Position: int
  Label: string voption
  Props: ImmutableArray<Prop>
  Args: ImmutableArray<Arg>
  Children: ImmutableArray<Node>
}

/// Where in a KDL document an unexpected token appeared.
[<RequireQualifiedAccess>]
type KdlTokenContext =
  | Value
  | Node
  | InsideNode of kind: string

/// Typed failure cause produced by XML/KDL parsing, document resolution,
/// or Flow document emission.
[<RequireQualifiedAccess>]
type MarkupFailure =
  // Parse failures
  | EmptyDocument
  | TextNotMarkup of element: string * text: string
  | XmlParse of message: string
  | KdlParse of message: string
  | DisallowedLiteral of literal: string
  | UnexpectedToken of token: string * context: KdlTokenContext
  | InvalidSlashdash
  | UnclosedBrace of kind: string
  | TrailingNodeAfterBrace
  | UnbalancedBrace
  | UnexpectedEquals
  // Document structure and declaration failures
  | MissingMap
  | MultipleMaps of count: int
  | InvalidRootNode of kind: string
  | UnknownElement of name: string
  | ReservedElementName of name: string
  | DuplicateElement of name: string
  | SurfaceElementCollision of name: string
  | MissingElementName
  | ElementTakesSizeOnly of property: string
  | InvalidElementSize of axis: string * got: string option
  | ElementNeedsBothDimensions
  | ElementExtentMismatch of
    name: string *
    stated: int *
    actual: int *
    isStyleSize: bool *
    isHorizontal: bool
  | InvalidLayerPlacement
  | MissingLayerName
  | DuplicateLayer of name: string
  | EmptyLayer of name: string
  | LayerExtraArgs of count: int
  | LayerExtraProps of count: int
  | RepeatCapExceeded of count: int * cap: int
  | RepeatExpansionExceeded of cap: int
  // Property, scalar, track, and area failures
  | DuplicateProperty of kind: string * name: string
  | MissingArg of kind: string * name: string
  | ExtraArgs of kind: string * count: int
  | UnknownProperty of name: string
  | PropertyExpectsNumber of name: string
  | PropertyExpectsWord of name: string
  | PropertyExpectsAxis of name: string * got: string
  | PropertyExpectsPack of name: string * got: string
  | StyleListProperty of name: string
  | EmptyListProperty of kind: string * name: string
  | ListPropAsChild of kind: string
  | NonPositiveTrackRatio
  | NonPositiveFixedTrack
  | InvalidTrack of token: string
  | EmptyAreaRow of kind: string
  | AreaRowTooWide of container: string * nameCount: int * colCount: int
  | NonPositiveMapDimensions
  | DuplicateMapDimension of kind: string * axis: string
  // Statement, operation, and surface failures
  | UnknownStatement of kind: string
  | UnknownOpArg of kind: string * argName: string
  | ExpectedWholeNumber of kind: string * name: string * got: string option
  | ExpectedCellWord of kind: string * slot: string * got: string option
  | ExpectedKernelName of kind: string * slot: string
  | UnknownKernel of name: string
  | ExpectedAxisWord of kind: string * slot: string * got: string option
  | SpanningWordInArea of word: string * span: InstanceSpan
  | IncompleteSpan
  | SurfaceCannotStateSpan of word: string
  | NonPositiveSpan of across: int * deep: int
  | HexSpanCannotUseSpanXZ of word: string
  | SetDuplicateAxisSpelling
  | SetMixedPlacement
  | SetMissingPlacement
  | SurfaceElementUnknownKernel of element: string * kernel: string
  | SurfaceElementSpanInArea of element: string * span: InstanceSpan
  | SurfaceElementReservedName of element: string
  // Container layout and build failures
  | GridGapMismatch of container: string
  | ExactPlacementOutsideStack of container: string * child: string
  | UnknownArea of container: string * area: string
  | AreaMixedWithCoordinates of container: string * area: string
  | AreaWithSpan of container: string
  | InvalidSlot of
    container: string *
    col: int option *
    row: int option *
    colspan: int *
    rowspan: int
  | SlotOutOfRange of
    container: string *
    col: int *
    colspan: int *
    colCount: int
  | FlowChildWithSpan of container: string
  | MultipleLayersForSingleBuild of layers: string[]
  | SpanningWordInSingleBuild
  | LayerOccupancy of layer: string * error: OccupancyError
  | LayoutFailed of message: string

/// A typed markup failure paired with its formatted source location
/// (empty when the front-end does not track positions).
type MarkupError = {
  Failure: MarkupFailure
  Location: string
}

module MarkupError =
  /// Creates a `MarkupError` without a source location.
  val ofFailure: failure: MarkupFailure -> MarkupError
  /// Creates a `MarkupError` with a formatted source location (leading/trailing spaces trimmed).
  val atLocation: location: string -> failure: MarkupFailure -> MarkupError
  /// Formats a `MarkupError` as a human-readable diagnostic message.
  val format: error: MarkupError -> string

/// Format-neutral helpers over the node tree. The front-ends (`Xml`,
/// `Kdl`) produce `Node` trees the resolver consumes without seeing the
/// text format.
module Markup =
  /// The line and column of a character offset, for positioned error
  /// messages. A negative offset means the front-end does not track
  /// positions; the caller gets an empty string and says so itself.
  val inline where: src: string -> position: int -> string
  /// The positioned half of an error message: `" (line:col)"` when the
  /// front-end tracks positions, `""` when it does not.
  val inline at: src: string -> position: int -> string
