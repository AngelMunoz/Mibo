namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Collections.Frozen

/// <summary>An adaptive map over a fixed, immutable value. The value is computed once, at first read.</summary>
type ConstantMap<'K, 'V when 'K: equality> =
  new:
    [<InlineIfLambda>] create: (unit -> FrozenDictionary<'K, 'V>) ->
      ConstantMap<'K, 'V>

  interface IAdaptiveMap<'K, 'V>
  interface IDisposable

/// <summary>
/// Maps every entry of a map (or chooses, when the mapping returns
/// <c>ValueNone</c> to drop an entry).
/// </summary>
type MapMapNode<'K, 'V, 'U when 'K: equality> =
  new:
    source: IAdaptiveMap<'K, 'V> *
    [<InlineIfLambda>] mapping: ('K -> 'V -> 'U voption) ->
      MapMapNode<'K, 'V, 'U>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveMap<'K, 'U>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>Keeps the entries of a map that satisfy a predicate.</summary>
type FilterMapNode<'K, 'V when 'K: equality> =
  new:
    source: IAdaptiveMap<'K, 'V> *
    [<InlineIfLambda>] predicate: ('K -> 'V -> bool) ->
      FilterMapNode<'K, 'V>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// Merges two maps with a mapping over both side values (voptions). The
/// mapping decides the semantics: choose2, intersect(With), union(With) are
/// all this node with different mappings (FDA models them all on
/// Choose2VReader). The mapping is called only when at least one side has a
/// value; the sides' current values are tracked per key.
/// </summary>
type Choose2MapNode<'K, 'V1, 'V2, 'V3 when 'K: equality> =
  new:
    left: IAdaptiveMap<'K, 'V1> *
    right: IAdaptiveMap<'K, 'V2> *
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
      Choose2MapNode<'K, 'V1, 'V2, 'V3>

  interface Collections.ISideMapSinkTarget
  interface IAdaptiveMap<'K, 'V3>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>Internal. State of a set-to-map node (one value per key).</summary>
[<NoComparison>]
[<Struct>]
type internal SetToMapState<'K, 'V, 'T when 'K: equality> =
  val mutable Version: int64
  val mutable Sinks: SinkList
  val mutable DepVersions: int64[]
  val mutable Data: Dictionary<'K, 'V>
  val mutable Journal: SetDelta<'T>
  val mutable Out: MapDelta<'K, 'V>

  new:
    version: int64 *
    sinks: SinkList *
    depVersions: int64 array *
    data: Dictionary<'K, 'V> *
    journal: SetDelta<'T> *
    out: MapDelta<'K, 'V> ->
      SetToMapState<'K, 'V, 'T>

  static member internal Create: depCount: int -> SetToMapState<'K, 'V, 'a>

/// <summary>
/// A map from a set: every element maps to an entry. When multiple elements
/// map to one key, the last value wins (<c>ofASetIgnoreDuplicates</c>); a
/// removal of an entry whose value is not the current one is a no-op (gated).
/// <c>mapSet</c> uses an unconditional removal (a set key appears once).
/// </summary>
type SetToMapNode<'K, 'V, 'T when 'K: equality and 'T: equality> =
  new:
    source: IAdaptiveSet<'T> *
    [<InlineIfLambda>] toEntry: ('T -> 'K * 'V) *
    gated: bool ->
      SetToMapNode<'K, 'V, 'T>

  interface ISetDeltaSink<'T>
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>Internal. State of a keep-all set-to-map node (per-key value sets).</summary>
[<NoComparison>]
[<Struct>]
type internal SetToMapKeepAllState<'K, 'V, 'T when 'K: equality> =
  val mutable Version: int64
  val mutable Sinks: SinkList
  val mutable DepVersions: int64[]
  val mutable Data: Dictionary<'K, HashSet<'V>>
  val mutable Journal: SetDelta<'T>
  val mutable Out: MapDelta<'K, HashSet<'V>>

  new:
    version: int64 *
    sinks: SinkList *
    depVersions: int64 array *
    data: Dictionary<'K, HashSet<'V>> *
    journal: SetDelta<'T> *
    out: MapDelta<'K, HashSet<'V>> ->
      SetToMapKeepAllState<'K, 'V, 'T>

  static member internal Create:
    depCount: int -> SetToMapKeepAllState<'K, 'V, 'a>

/// <summary>
/// A map from a set of entries: every key keeps ALL its values in a HashSet
/// (<c>ofASet</c>/<c>ofASetMapped</c> FDA parity). A changed value set emits a
/// fresh HashSet in the delta (reference identity: downstream nodes compare
/// stored values by equality).
/// </summary>
type SetToMapKeepAllNode<'K, 'V, 'T when 'K: equality and 'T: equality> =
  new:
    source: IAdaptiveSet<'T> * [<InlineIfLambda>] toEntry: ('T -> 'K * 'V) ->
      SetToMapKeepAllNode<'K, 'V, 'T>

  interface ISetDeltaSink<'T>
  interface IAdaptiveMap<'K, HashSet<'V>>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>Internal. State of a map-to-set node (keys or distinct values).</summary>
[<NoComparison>]
[<Struct>]
type internal MapToSetState<'K, 'V, 'T when 'K: equality and 'T: equality> =
  val mutable Version: int64
  val mutable Sinks: SinkList
  val mutable DepVersions: int64[]
  val mutable Mirror: Dictionary<'K, 'T>
  val mutable Out: RefCountedSet<'T>
  val mutable Journal: MapDelta<'K, 'V>
  val mutable OutDelta: SetDelta<'T>

  new:
    version: int64 *
    sinks: SinkList *
    depVersions: int64 array *
    mirror: Dictionary<'K, 'T> *
    out: RefCountedSet<'T> *
    journal: MapDelta<'K, 'V> *
    outDelta: SetDelta<'T> ->
      MapToSetState<'K, 'V, 'T>

  static member internal Create: depCount: int -> MapToSetState<'K, 'a, 'T>

/// <summary>
/// A set from a map: every entry contributes the selected value (the key for
/// <c>toASet</c>, the value for <c>toASetValues</c>). Equal selections share
/// one reference count: an entry removal drops the output element only when
/// the last contributing entry disappears.
/// </summary>
type MapToSetNode<'K, 'V, 'T when 'K: equality and 'T: equality> =
  new:
    source: IAdaptiveMap<'K, 'V> * [<InlineIfLambda>] select: ('K -> 'V -> 'T) ->
      MapToSetNode<'K, 'V, 'T>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive map over an adaptive value of a sequence of entries. Every
/// change of the value replaces the whole state and emits the diff as the
/// delta (the rebuild boundary, like <see cref="OfAvalSetNode"/>).
/// </summary>
type OfAvalMapNode<'K, 'V, 'S when 'K: equality and 'S :> seq<'K * 'V>> =
  new: value: IAdaptiveValue<'S> -> OfAvalMapNode<'K, 'V, 'S>
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// An adaptive map whose content is driven by a compute function (FDA
/// <c>AMap.custom</c> parity, pull model like <see cref="CustomSetNode"/>).
/// The compute receives the current view and a delta builder and appends the
/// operations that describe the change since the previous call.
/// </summary>
type CustomMapNode<'K, 'V when 'K: equality> =
  new:
    [<InlineIfLambda>] compute:
      (IReadOnlyDictionary<'K, 'V> -> MapDeltaBuilder<'K, 'V> -> unit) ->
      CustomMapNode<'K, 'V>

  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// An adaptive map bound to a scalar value (<c>AMap.bind</c>, PLAN.md Section
/// 7.4): <c>mapping value</c> selects the inner map; when the value changes, the
/// whole inner map is swapped (old content removed, new content added) and the
/// old inner sink is unregistered eagerly (FDA <c>BindReader</c> semantics;
/// ANALYSIS-FDA.md Pitfall 1). The inner map's own changes flow through a
/// journal. Registration is lazy (first read); disposal unregisters everything.
/// </summary>
type BindMapNode<'K, 'V, 'T when 'K: equality> =
  new:
    value: IAdaptiveValue<'T> *
    [<InlineIfLambda>] mapping: ('T -> IAdaptiveMap<'K, 'V>) ->
      BindMapNode<'K, 'V, 'T>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// An adaptive map of a list of entries (FDA <c>AMap.ofAList</c> parity). The
/// list deltas are converted to map deltas: an insert or update sets the key,
/// a remove drops the key. The mirror (key per input position) is aligned
/// with the source; a key update replaces the entry in place.
/// </summary>
type AListToMapNode<'K, 'V when 'K: equality> =
  new: source: IAdaptiveList<'K * 'V> -> AListToMapNode<'K, 'V>
  interface IListDeltaSink<'K * 'V>
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// An adaptive list of a map's entries (FDA <c>AMap.toAList</c> parity, poll
/// node). The order is the map's iteration order, stable while the map does
/// not change; every read rebuilds and emits the positional diff.
/// </summary>
type MapToAListNode<'K, 'V when 'K: equality> =
  new: source: IAdaptiveMap<'K, 'V> -> MapToAListNode<'K, 'V>
  interface IAdaptiveList<'K * 'V>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// Maps every entry, disposing the mapped value when its key leaves (FDA
/// <c>AMap.mapUse</c> parity). The mapped values are stable (the mapping runs
/// once per key). Disposing the node disposes all live mapped values and
/// clears the output.
/// </summary>
type MapUseMapNode<'K, 'V, 'W
  when 'K: equality and 'W: equality and 'W :> IDisposable> =
  new:
    source: IAdaptiveMap<'K, 'V> * [<InlineIfLambda>] mapping: ('K -> 'V -> 'W) ->
      MapUseMapNode<'K, 'V, 'W>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveMap<'K, 'W>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// A per-key lookup over an adaptive map (the node behind <c>AMap.tryFind</c>
/// and <c>AMap.find</c>). Registers nothing; the key's current value is
/// re-read at the next read after a write, and the version advances only when
/// the value at that key actually changed (read-time equality gate). Writes
/// to unrelated keys cost this node and its consumers nothing — and the
/// write itself costs nothing either (no sink registration, no delivery).
/// </summary>
/// <remarks>
/// The re-sync re-reads the source view and applies the key lookup; it
/// matches <c>MapReduceNode.Drain</c>'s application order trivially (a set
/// wins for a key that appears in both, which a net delta never produces).
/// </remarks>
type MapLookupNode<'K, 'V when 'K: equality> =
  new: source: IAdaptiveMap<'K, 'V> * key: 'K -> MapLookupNode<'K, 'V>
  interface IAdaptiveValue<'V voption>
  interface IDisposable

/// <summary>
/// A count over an adaptive map, projected through <paramref name="view"/>
/// (the node behind <c>AMap.count</c> with <c>id</c> and <c>AMap.isEmpty</c>
/// with <c>fun c -&gt; c = 0</c>). Registers nothing: the count is re-read at
/// the next read after a write (O(1) for a materialized source); the version
/// advances only when the projected output changed, so an update of an
/// existing key (no count change) or a count change that the projection
/// collapses (2 -&gt; 3 under isEmpty) costs this node and its consumers
/// nothing.
/// </summary>
/// <remarks>
/// No mirror is kept: the source view's <c>Count</c> is exact (it already
/// distinguishes a Set on a new key from an update of an existing one).
/// The view projection runs at re-sync time: keep it cheap (the built-in
/// uses are <c>id</c> and <c>fun c -&gt; c = 0</c>).
/// </remarks>
type MapCountNode<'K, 'V, 'Out when 'K: equality> =
  new:
    source: IAdaptiveMap<'K, 'V> * [<InlineIfLambda>] view: (int -> 'Out) ->
      MapCountNode<'K, 'V, 'Out>

  interface IAdaptiveValue<'Out>
  interface IDisposable

/// <summary>
/// A live per-group map (the value of a <c>AMap.groupBy</c> output entry).
/// The owning <see cref="GroupByMapNode&lt;'K,'V,'G&gt;"/> is its only
/// writer: it applies one set/remove entry at a time (equal-value elision)
/// and delivers the delta to its own consumers. The node is garbage
/// collected with its group (weak sink references, no manual disposal).
/// </summary>
type internal GroupMapChildNode<'K, 'V when 'K: equality> =
  internal new: unit -> GroupMapChildNode<'K, 'V>
  member internal Count: int
  /// Apply one set entry (equal-value elision) and deliver the delta.
  member internal ApplySetOne: k: 'K * v: 'V -> unit
  /// Apply one remove entry and deliver the delta.
  member internal ApplyRemOne: k: 'K -> unit
  interface IAdaptiveMap<'K, 'V>
  interface IMapSinkRegistry
  interface IDisposable

/// <summary>
/// Groups the entries of an adaptive map by a computed key (the node behind
/// <c>AMap.groupBy</c>). The output entries are live adaptive maps
/// (<see cref="GroupMapChildNode&lt;'K,'V&gt;"/>); group-content changes
/// reach the consumers through the children (their deltas and versions), so
/// the output map's version moves only for group add/remove. A group
/// disappears when it becomes empty (removed at the next drain); a key whose
/// value changes group is moved between children.
/// </summary>
type GroupByMapNode<'K, 'V, 'G when 'K: equality and 'G: equality> =
  new:
    source: IAdaptiveMap<'K, 'V> * [<InlineIfLambda>] keyOf: ('K -> 'V -> 'G) ->
      GroupByMapNode<'K, 'V, 'G>

  interface IMapDeltaSink<'K, 'V>
  interface IAdaptiveMap<'G, amap<'K, 'V>>
  interface IDisposable
  interface IMapSinkRegistry
