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
  let ofFailure(failure: MarkupFailure) : MarkupError = {
    Failure = failure
    Location = ""
  }

  /// Creates a `MarkupError` with a formatted source location (leading/trailing spaces trimmed).
  let atLocation (location: string) (failure: MarkupFailure) : MarkupError = {
    Failure = failure
    Location = location.Trim()
  }

  /// Formats a `MarkupError` as a human-readable diagnostic message.
  let format(error: MarkupError) : string =
    let body =
      match error.Failure with
      | MarkupFailure.EmptyDocument -> "the document has no root element"
      | MarkupFailure.TextNotMarkup(element, text) ->
        $"<{element}> contains text that is not markup: '{text}'"
      | MarkupFailure.XmlParse msg
      | MarkupFailure.KdlParse msg
      | MarkupFailure.LayoutFailed msg -> msg
      | MarkupFailure.DisallowedLiteral literal ->
        $"{literal} is not used in stamp markup"
      | MarkupFailure.UnexpectedToken(token, KdlTokenContext.Value) ->
        $"unexpected token {token} where a value was expected"
      | MarkupFailure.UnexpectedToken(token, KdlTokenContext.Node) ->
        $"unexpected token {token}; expected a node"
      | MarkupFailure.UnexpectedToken(token, KdlTokenContext.InsideNode kind) ->
        $"unexpected token {token} in node '{kind}'"
      | MarkupFailure.InvalidSlashdash ->
        "'/-' is supported before whole nodes only"
      | MarkupFailure.UnclosedBrace kind -> $"unclosed '}}' in node '{kind}'"
      | MarkupFailure.TrailingNodeAfterBrace ->
        "a node cannot follow '}' on the same line"
      | MarkupFailure.UnbalancedBrace -> "unbalanced '}'"
      | MarkupFailure.UnexpectedEquals -> "unexpected '='"
      | MarkupFailure.MissingMap ->
        "the document needs a map node with two dimensions: `map 36 20`, `map w=36 h=20`, or one of each"
      | MarkupFailure.MultipleMaps count ->
        $"the document holds {count} map nodes; one document is one map"
      | MarkupFailure.InvalidRootNode kind ->
        $"'{kind}' is not a root node: a document holds one map and its element and style declarations"
      | MarkupFailure.UnknownElement name -> $"unknown element '{name}'"
      | MarkupFailure.ReservedElementName name ->
        $"'{name}' is a name the markup vocabulary owns, so an element cannot take it"
      | MarkupFailure.DuplicateElement name ->
        $"the element '{name}' is defined twice"
      | MarkupFailure.SurfaceElementCollision name ->
        $"the element '{name}' collides with the game's surface element of that name"
      | MarkupFailure.MissingElementName -> "an element definition needs a name"
      | MarkupFailure.ElementTakesSizeOnly propName ->
        $"an element definition takes w= and h= only, got '{propName}'"
      | MarkupFailure.InvalidElementSize(axis, Some got) ->
        $"an element definition's {axis}= wants a whole number, got '{got}'"
      | MarkupFailure.InvalidElementSize(axis, None) ->
        $"an element definition's {axis}= wants a whole number"
      | MarkupFailure.ElementNeedsBothDimensions ->
        "an element definition needs w= and h= together"
      | MarkupFailure.ElementExtentMismatch(name,
                                            stated,
                                            actual,
                                            isStyleSize,
                                            isHorizontal) ->
        let verb =
          match isStyleSize, isHorizontal with
          | true, true -> "states w="
          | true, false -> "states h="
          | false, true -> "declares w="
          | false, false -> "declares h="

        let side = if isHorizontal then "across" else "deep"
        $"the element '{name}' {verb} {stated}, but the span in its body covers {actual} cells {side}"
      | MarkupFailure.InvalidLayerPlacement ->
        "`layer` is legal only directly under the map"
      | MarkupFailure.MissingLayerName ->
        "a layer needs a name: a word argument, or the 'name' property"
      | MarkupFailure.DuplicateLayer name -> $"layer '{name}' is declared twice"
      | MarkupFailure.EmptyLayer name ->
        $"layer '{name}' holds no statements or children"
      | MarkupFailure.LayerExtraArgs count ->
        $"a layer takes one name and nothing else: {count} extra argument(s)"
      | MarkupFailure.LayerExtraProps count ->
        $"a layer takes one name and nothing else: {count} extra property(ies)"
      | MarkupFailure.RepeatCapExceeded(count, cap) ->
        $"repeat count {count} is past the {cap} cap"
      | MarkupFailure.RepeatExpansionExceeded cap ->
        $"the repeat expansion is past the {cap} node cap"
      | MarkupFailure.DuplicateProperty(kind, name) ->
        $"`{kind}` states the property '{name}' more than once"
      | MarkupFailure.MissingArg(kind, name) -> $"'{kind}' wants '{name}'"
      | MarkupFailure.ExtraArgs(kind, count) ->
        $"'{kind}' has {count} extra argument(s)"
      | MarkupFailure.UnknownProperty name -> $"unknown property '{name}'"
      | MarkupFailure.PropertyExpectsNumber name ->
        $"property '{name}' wants a number"
      | MarkupFailure.PropertyExpectsWord name ->
        $"property '{name}' wants a word"
      | MarkupFailure.PropertyExpectsAxis(name, got) ->
        $"property '{name}' wants an axis word (start, center, end, stretch), got '{got}'"
      | MarkupFailure.PropertyExpectsPack(name, got) ->
        $"property '{name}' wants stack, flow or scatter, got '{got}'"
      | MarkupFailure.StyleListProperty name ->
        $"a style rule cannot state '{name}': cols, rows and areas belong to the container"
      | MarkupFailure.EmptyListProperty(kind, name) ->
        $"`{kind}` states an empty '{name}'"
      | MarkupFailure.ListPropAsChild kind ->
        let example =
          if kind = "areas" then
            "areas=\"road woods; road lake\""
          else
            $"{kind}=\"auto fixed 3\""

        $"'{kind}' is a property of the container: state it as {example}"
      | MarkupFailure.NonPositiveTrackRatio -> "track ratios must be positive"
      | MarkupFailure.NonPositiveFixedTrack ->
        "a fixed track wants a positive number"
      | MarkupFailure.InvalidTrack token ->
        $"a track wants a ratio, 'fixed n' or 'auto', got '{token}'"
      | MarkupFailure.EmptyAreaRow kind ->
        $"in '{kind}': an area row needs at least one name"
      | MarkupFailure.AreaRowTooWide(container, nameCount, colCount) ->
        $"in the '{container}' container: an area row has {nameCount} names but {colCount} column(s)"
      | MarkupFailure.NonPositiveMapDimensions ->
        "map dimensions must be positive"
      | MarkupFailure.DuplicateMapDimension(kind, axis) ->
        $"`{kind}` defines '{axis}' more than once"
      | MarkupFailure.UnknownStatement kind -> $"unknown statement '{kind}'"
      | MarkupFailure.UnknownOpArg(kind, argName) ->
        $"'{kind}' has no argument '{argName}'"
      | MarkupFailure.ExpectedWholeNumber(kind, name, Some got) ->
        $"`{kind}` wants a whole number for '{name}', got '{got}'"
      | MarkupFailure.ExpectedWholeNumber(kind, name, None) ->
        $"`{kind}` wants a whole number for '{name}', not a decimal"
      | MarkupFailure.ExpectedCellWord(kind, slot, Some got) ->
        $"`{kind}` wants a cell word for '{slot}', got '{got}'"
      | MarkupFailure.ExpectedCellWord(kind, slot, None) ->
        $"`{kind}` wants a cell word for '{slot}'"
      | MarkupFailure.ExpectedKernelName(kind, slot) ->
        $"`{kind}` wants a kernel name for '{slot}'"
      | MarkupFailure.UnknownKernel name -> $"unknown kernel '{name}'"
      | MarkupFailure.ExpectedAxisWord(kind, slot, Some got) ->
        $"'{kind}' wants an axis word (start, center, end, stretch) for '{slot}', got '{got}'"
      | MarkupFailure.ExpectedAxisWord(kind, slot, None) ->
        $"'{kind}' wants an axis word for '{slot}'"
      | MarkupFailure.SpanningWordInArea(word, span) ->
        $"the word '{word}' spans {Occupancy.describe span}, so only set may place it"
      | MarkupFailure.IncompleteSpan ->
        "'set' states a span with both spanX and spanZ"
      | MarkupFailure.SurfaceCannotStateSpan word ->
        $"the surface cannot state a span, so '{word}' keeps its own"
      | MarkupFailure.NonPositiveSpan(across, deep) ->
        $"a span covers at least one cell: got spanX={across} spanZ={deep}"
      | MarkupFailure.HexSpanCannotUseSpanXZ word ->
        $"the word '{word}' is a hex span, so spanX and spanZ cannot size it"
      | MarkupFailure.SetDuplicateAxisSpelling ->
        "'set' takes one spelling per axis: halign/hplace, valign/vplace"
      | MarkupFailure.SetMixedPlacement ->
        "'set' places by x= y= coordinates or by alignment, not both"
      | MarkupFailure.SetMissingPlacement ->
        "'set' wants x= y= coordinates, hplace= vplace= alignment, or a cell to anchor"
      | MarkupFailure.SurfaceElementUnknownKernel(element, kernel) ->
        $"the element '{element}' references the unknown kernel '{kernel}'"
      | MarkupFailure.SurfaceElementSpanInArea(element, span) ->
        $"the element '{element}' paints an area with a word that spans {Occupancy.describe span}; only set may place a spanning word"
      | MarkupFailure.SurfaceElementReservedName element ->
        $"the surface element '{element}' uses a name the markup vocabulary owns"
      | MarkupFailure.GridGapMismatch container ->
        $"the '{container}' grid takes one gap for both axes; gapx= and gapy= differ"
      | MarkupFailure.ExactPlacementOutsideStack(container, child) ->
        $"in the '{container}' container: the child '{child}' uses x= and y= exact placement, which works in the stack pack; a flow or scatter child places by area, slot, or the pack rule"
      | MarkupFailure.UnknownArea(container, area) ->
        $"in the '{container}' grid: no area named '{area}' in the declared areas"
      | MarkupFailure.AreaMixedWithCoordinates(container, area) ->
        $"in the '{container}' grid: a child places by area= or by col=/row=, not both ('{area}')"
      | MarkupFailure.AreaWithSpan container ->
        $"in the '{container}' grid: an area child fills its whole area; colspan=/rowspan= needs col= or row="
      | MarkupFailure.InvalidSlot(container, col, row, colspan, rowspan) ->
        match col, row with
        | Some c, Some r ->
          $"in the '{container}' grid: slot placement wants non-negative col=/row= and spans of at least one (got col {c}, row {r}, colspan {colspan}, rowspan {rowspan})"
        | Some c, None ->
          $"in the '{container}' grid: slot placement wants non-negative col= and spans of at least one (got col {c}, colspan {colspan}, rowspan {rowspan})"
        | None, Some r ->
          $"in the '{container}' grid: slot placement wants non-negative row= and spans of at least one (got row {r}, colspan {colspan}, rowspan {rowspan})"
        | None, None ->
          $"in the '{container}' grid: slot placement wants non-negative col=/row= and spans of at least one (got colspan {colspan}, rowspan {rowspan})"
      | MarkupFailure.SlotOutOfRange(container, col, colspan, colCount) ->
        $"in the '{container}' grid: col {col} with span {colspan} runs past the {colCount} declared cols"
      | MarkupFailure.FlowChildWithSpan container ->
        $"in the '{container}' grid: a flow child takes the next free cell; colspan=/rowspan= needs col= or row="
      | MarkupFailure.MultipleLayersForSingleBuild layers ->
        let names = layers |> Array.map(fun n -> $"'{n}'") |> String.concat ", "
        $"the document holds {layers.Length} layers ({names}); DocFlow.buildLayers builds every layer"
      | MarkupFailure.SpanningWordInSingleBuild ->
        "the document places a spanning word, so the map needs its occupancy: DocFlow.buildLayers builds it"
      | MarkupFailure.LayerOccupancy(layer, occupancyError) ->
        $"layer '{layer}': {OccupancyError.format occupancyError}"

    if String.IsNullOrEmpty error.Location then
      body
    else
      $"{body} {error.Location}"

/// Format-neutral helpers over the node tree. The front-ends (`Xml`,
/// `Kdl`) produce `Node` trees the resolver consumes without seeing the
/// text format.
module Markup =

  /// The line and column of a character offset, for positioned error
  /// messages. A negative offset means the front-end does not track
  /// positions; the caller gets an empty string and says so itself.
  let inline where (src: string) (position: int) : string =
    if position < 0 then
      ""
    else
      let mutable line = 1
      let mutable lineStart = 0
      let last = min (position - 1) (src.Length - 1)

      for i in 0..last do
        if src[i] = '\n' then
          line <- line + 1
          lineStart <- i + 1

      $"{line}:{position - lineStart + 1}"

  /// The positioned half of an error message: `" (line:col)"` when the
  /// front-end tracks positions, `""` when it does not.
  let inline at (src: string) (position: int) : string =
    match where src position with
    | "" -> ""
    | w -> $" ({w})"
