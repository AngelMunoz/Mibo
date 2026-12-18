namespace Mibo.Adaptive

open System
open System.Collections.Generic

/// <summary>
/// An incremental reduction protocol over elements of type 'a: the state 's is
/// updated with <c>add</c> for added elements and <c>sub</c> for removed ones.
/// <c>sub</c> returns <c>ValueNone</c> when it cannot invert the removal; the
/// library then recomputes the state from the current collection. <c>view</c>
/// projects the state to the observed value.
/// </summary>
/// <remarks>
/// Parity: FDA <c>AdaptiveReduction</c> (AdaptiveValue/AdaptiveReduction.fs).
/// Order of element application is undefined.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AdaptiveReduction<'a, 's, 'v> = {
  /// <summary>The initial state.</summary>
  seed: 's
  /// <summary>Applies one added element to the state.</summary>
  add: 's -> 'a -> 's
  /// <summary>
  /// Inverts one removed element. Returns <c>ValueNone</c> when the removal
  /// cannot be inverted; the library recomputes from the current collection.
  /// </summary>
  sub: 's -> 'a -> 's voption
  /// <summary>Projects the state to the observed value.</summary>
  view: 's -> 'v
}

/// <summary>Combinators for building <see cref="AdaptiveReduction"/> values.</summary>
module AdaptiveReduction =
  /// <summary>Maps the observed value of a reduction.</summary>
  val inline mapOut:
    [<InlineIfLambda>] mapping: ('v -> 'w) ->
    reduction: AdaptiveReduction<'a, 's, 'v> ->
      AdaptiveReduction<'a, 's, 'w>

  /// <summary>
  /// Composes two reductions over the same element in parallel (FDA
  /// <c>AdaptiveReduction.par</c> parity; tuple state). The subtract falls
  /// back to a full recompute when either side cannot invert.
  /// </summary>
  val inline par:
    left: AdaptiveReduction<'a, 's, 'v> ->
    right: AdaptiveReduction<'a, 't, 'w> ->
      AdaptiveReduction<'a, ('s * 't), ('v * 'w)>

  /// <summary>
  /// Composes two reductions over the same element in parallel (FDA
  /// <c>AdaptiveReduction.structpar</c> parity; struct state, no tuple
  /// allocation).
  /// </summary>
  val inline structpar:
    left: AdaptiveReduction<'a, 's, 'v> ->
    right: AdaptiveReduction<'a, 't, 'w> ->
      AdaptiveReduction<'a, struct ('s * 't), struct ('v * 'w)>

  /// <summary>
  /// Maps the element side of a reduction (FDA <c>AdaptiveReduction.mapIn</c>
  /// parity).
  /// </summary>
  val inline mapIn:
    [<InlineIfLambda>] mapping: ('a -> 'b) ->
    reduction: AdaptiveReduction<'b, 's, 'v> ->
      AdaptiveReduction<'a, 's, 'v>

  /// <summary>Counts the elements (FDA <c>AdaptiveReduction.count</c> parity).</summary>
  val count<'a> : AdaptiveReduction<'a, int, int>

  /// <summary>A reduction with an invertible subtract operation.</summary>
  val inline group:
    zero: 's ->
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    subtract: ('s -> 'a -> 's) ->
      AdaptiveReduction<'a, 's, 's>

  /// <summary>A reduction whose subtract may fall back to a full recompute.</summary>
  val inline halfGroup:
    zero: 's ->
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    trySubtract: ('s -> 'a -> 's voption) ->
      AdaptiveReduction<'a, 's, 's>

  /// <summary>A reduction that recomputes the whole state on every removal.</summary>
  val inline fold:
    zero: 's ->
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
      AdaptiveReduction<'a, 's, 's>

  /// <summary>Counts the elements for which the mapped value is true.</summary>
  val countPositive: AdaptiveReduction<bool, int, int>
  /// <summary>Counts the elements for which the mapped value is false.</summary>
  val countNegative: AdaptiveReduction<bool, int, int>

  /// <summary>Sums the mapped values. Needs an additive numeric type.</summary>
  val inline sum< ^a
    when ^a: (static member Zero: ^a)
    and ^a: (static member (+): ^a * ^a -> ^a)
    and ^a: (static member (-): ^a * ^a -> ^a)> :
    unit -> AdaptiveReduction< ^a, ^a, ^a >

  /// <summary>The minimum of the mapped values, or ValueNone when empty. A removal recomputes.</summary>
  val inline tryMin:
    unit -> AdaptiveReduction<'a, 'a voption, 'a voption> when 'a: comparison

  /// <summary>The maximum of the mapped values, or ValueNone when empty. A removal recomputes.</summary>
  val inline tryMax:
    unit -> AdaptiveReduction<'a, 'a voption, 'a voption> when 'a: comparison

/// <summary>
/// A delta-driven reduction over a set. Registers as a delta sink on
/// the source; the journal is applied to the reduction state on read (drain),
/// with a full recompute fallback when <c>sub</c> cannot invert a removal.
/// Implements the scalar protocol: version and dependency snapshot.
/// </summary>
type SetReduceNode<'a, 'b, 's, 'v when 'a: equality> =
  new:
    source: IAdaptiveSet<'a> *
    [<InlineIfLambda>] mapping: ('a -> 'b) *
    reduction: AdaptiveReduction<'b, 's, 'v> ->
      SetReduceNode<'a, 'b, 's, 'v>

  interface ISetDeltaSink<'a>
  interface IAdaptiveValue<'v>
  interface IDisposable

/// <summary>
/// A reduction over an adaptive list (FDA <c>AList.reduce</c> parity). The
/// reduction state is maintained per delta: an insert adds the mapped value,
/// a remove subtracts it (falling back to a full recompute when the reduction
/// cannot invert, e.g. <c>AdaptiveReduction.fold</c>), an update subtracts the
/// old and adds the new. The mirror is aligned with the input positions, so
/// structural ops shift it with the source. Order-sensitive reductions are the
/// user's contract (the reduction's add/sub must be delta-consistent), the
/// same contract as the set/map reduction nodes.
/// </summary>
type ListReduceNode<'a, 'b, 's, 'v> =
  new:
    source: IAdaptiveList<'a> *
    [<InlineIfLambda>] mapping: ('a -> 'b) *
    reduction: AdaptiveReduction<'b, 's, 'v> ->
      ListReduceNode<'a, 'b, 's, 'v>

  interface IListDeltaSink<'a>
  interface IAdaptiveValue<'v>
  interface IDisposable

/// <summary>
/// A delta-driven reduction over a map. Keeps a mirror of the source
/// values so removals and updates can invert (<c>sub</c> receives the old
/// mapped value). The mapping is applied per journal element at drain time.
/// </summary>
type MapReduceNode<'k, 'a, 'b, 's, 'v when 'k: equality> =
  new:
    source: IAdaptiveMap<'k, 'a> *
    [<InlineIfLambda>] mapping: ('k -> 'a -> 'b) *
    reduction: AdaptiveReduction<'b, 's, 'v> ->
      MapReduceNode<'k, 'a, 'b, 's, 'v>

  interface IMapDeltaSink<'k, 'a>
  interface IAdaptiveValue<'v>
  interface IDisposable
