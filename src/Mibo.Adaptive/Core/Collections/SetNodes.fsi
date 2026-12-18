namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Collections.Frozen

/// <summary>An adaptive set over a fixed, immutable value. The value is computed once, at first read.</summary>
type ConstantSet<'T> =
  new: [<InlineIfLambda>] create: (unit -> FrozenSet<'T>) -> ConstantSet<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable

/// <summary>
/// Maps every element of a set (or chooses, when the mapping returns
/// <c>ValueNone</c> to drop an element). Duplicate outputs share one reference
/// count.
/// </summary>
type MapSetNode<'T, 'U when 'T: equality and 'U: equality> =
  new:
    source: IAdaptiveSet<'T> * [<InlineIfLambda>] mapping: ('T -> 'U voption) ->
      MapSetNode<'T, 'U>

  interface ISetDeltaSink<'T>
  interface IAdaptiveSet<'U>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>Keeps the elements of a set that satisfy a predicate.</summary>
type FilterSetNode<'T when 'T: equality> =
  new:
    source: IAdaptiveSet<'T> * [<InlineIfLambda>] predicate: ('T -> bool) ->
      FilterSetNode<'T>

  interface ISetDeltaSink<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>The union of two sets. One reference count per element across both sides.</summary>
type UnionSetNode<'T when 'T: equality> =
  new: left: IAdaptiveSet<'T> * right: IAdaptiveSet<'T> -> UnionSetNode<'T>
  interface ISetDeltaSink<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// A binary set operation over two sources: difference (left minus right),
/// intersect, or xor. Per-side reference counts drive the output membership.
/// </summary>
type TwoSourceSetNode<'T when 'T: equality> =
  new:
    op: TwoSetOp * left: IAdaptiveSet<'T> * right: IAdaptiveSet<'T> ->
      TwoSourceSetNode<'T>

  interface Collections.ITwoSetSinkTarget<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive set over an adaptive value of a sequence. Every change of the
/// value replaces the whole state and emits the diff as the delta (the value
/// carries no deltas; this node is the rebuild boundary, like FDA
/// <c>ASet.ofAVal</c>).
/// </summary>
type OfAvalSetNode<'T, 'S when 'T: equality and 'S :> seq<'T>> =
  new: value: IAdaptiveValue<'S> -> OfAvalSetNode<'T, 'S>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive set over an external reader function. The reader is called on
/// every read (poll); the node diffs the result against its state and emits
/// the diff as the delta. Pull-based: nothing marks this node, so consumers
/// must re-read it (FDA <c>ASet.ofReader</c> has the same pull model).
/// </summary>
type ReaderSetNode<'T when 'T: equality> =
  new: [<InlineIfLambda>] reader: (unit -> HashSet<'T>) -> ReaderSetNode<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive set whose content is driven by a compute function. The compute
/// receives the current view and a delta builder; it appends the operations
/// that describe the change since the previous call (consuming its own event
/// queue, for example). Called on every read (poll), like
/// <see cref="ReaderSetNode"/>. FDA <c>ASet.custom</c> parity, pull model.
/// </summary>
type CustomSetNode<'T when 'T: equality> =
  new:
    [<InlineIfLambda>] compute:
      (IReadOnlySet<'T> -> SetDeltaBuilder<'T> -> unit) ->
      CustomSetNode<'T>

  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive set that unions one inner adaptive set per source element
/// (<c>ASet.collect</c>, PLAN.md Section 7.4). The output is the refcounted
/// union of all contributions (the CountingHashSet role): an output element
/// disappears only when the last contributing inner set drops it. A removed
/// source element unregisters its inner sink eagerly (ANALYSIS-FDA.md
/// Pitfall 1). Registration is lazy (first read); disposal unregisters
/// everything.
/// </summary>
type CollectSetNode<'T, 'U when 'T: equality and 'U: equality> =
  new:
    source: IAdaptiveSet<'T> *
    [<InlineIfLambda>] mapping: ('T -> IAdaptiveSet<'U>) ->
      CollectSetNode<'T, 'U>

  interface Collections.ICollectTarget<'T, 'U>
  interface ISetDeltaSink<'T>
  interface IAdaptiveSet<'U>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive set bound to a scalar value (<c>ASet.bind</c>, PLAN.md Section
/// 7.4): <c>mapping value</c> selects the inner set; when the value changes, the
/// whole inner set is swapped (old content removed, new content added) and the
/// old inner sink is unregistered eagerly (FDA <c>BindReader</c> semantics;
/// ANALYSIS-FDA.md Pitfall 1). The inner set's own changes flow through a
/// journal. Registration is lazy (first read); disposal unregisters everything.
/// </summary>
type BindSetNode<'T, 'U when 'U: equality> =
  new:
    value: IAdaptiveValue<'T> *
    [<InlineIfLambda>] mapping: ('T -> IAdaptiveSet<'U>) ->
      BindSetNode<'T, 'U>

  interface ISetDeltaSink<'U>
  interface IAdaptiveSet<'U>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// Maps every element, disposing the mapped value when its last source
/// occurrence leaves (FDA <c>ASet.mapUse</c> parity). The mapped values are
/// stable (the mapping runs once per source element); the output is a set, so
/// two source elements mapping to one value are refcounted and the value is
/// disposed only when the last occurrence leaves. Disposing the node disposes
/// all live mapped values and clears the output.
/// </summary>
type MapUseSetNode<'A, 'B
  when 'A: equality and 'B: equality and 'B :> IDisposable> =
  new:
    source: IAdaptiveSet<'A> * [<InlineIfLambda>] mapping: ('A -> 'B) ->
      MapUseSetNode<'A, 'B>

  interface ISetDeltaSink<'A>
  interface IAdaptiveSet<'B>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// A per-element membership test over an adaptive set (the node behind
/// <c>ASet.contains</c>). Registers nothing; the membership is re-read at
/// the next read after a write, and the version advances only when the
/// watched element's membership actually changed. Writes to unrelated
/// elements cost nobody anything.
/// </summary>
/// <remarks>
/// The re-sync re-reads the source view; it matches
/// <c>SetReduceNode.Drain</c>'s application order trivially (removals
/// first, then additions).
/// </remarks>
type SetContainsNode<'T when 'T: equality> =
  new: source: IAdaptiveSet<'T> * element: 'T -> SetContainsNode<'T>
  interface IAdaptiveValue<bool>
  interface IDisposable

/// <summary>
/// A count over an adaptive set, projected through <paramref name="view"/>
/// (the node behind <c>ASet.count</c> with <c>id</c> and <c>ASet.isEmpty</c>
/// with <c>fun c -&gt; c = 0</c>). Registers nothing: the count is re-read at
/// the next read after a write; the version advances only when the projected
/// output changed, so a count change that the projection collapses
/// (2 -&gt; 3 under isEmpty) costs the node and its consumers nothing.
/// </summary>
/// <remarks>
/// The view projection runs at re-sync time: keep it cheap (the built-in
/// uses are <c>id</c> and <c>fun c -&gt; c = 0</c>).
/// </remarks>
type SetCountNode<'T, 'Out when 'T: equality> =
  new:
    source: IAdaptiveSet<'T> * [<InlineIfLambda>] view: (int -> 'Out) ->
      SetCountNode<'T, 'Out>

  interface IAdaptiveValue<'Out>
  interface IDisposable
