namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Collections.Frozen

/// <summary>
/// An adaptive set: either a changeable source or a derived node.
/// </summary>
/// <remarks>
/// <para>
/// <c>GetValue</c> returns a transient view of the internal state. The view is
/// valid only until the next write on the owner thread. Computations consume it;
/// they must not retain it or mutate it. <c>ASet.force</c> materializes an
/// immutable <see cref="FrozenSet&lt;'T&gt;"/> that is safe to retain; the library
/// never touches a forced value again.
/// </para>
/// <para>
/// Derived sets are disposable: disposal unregisters the node from its
/// dependencies and stops all delta processing. Disposing a changeable source is
/// a no-op; sources are owned by the application. Dispose derived nodes before
/// their consumers. Reading a disposed node throws.
/// </para>
/// </remarks>
type IAdaptiveSet<'T> =
  inherit IAdaptiveObject
  inherit IDisposable
  abstract member GetValue: unit -> IReadOnlySet<'T>

/// <summary>An abbreviation for <see cref="IAdaptiveSet&lt;'T&gt;"/> (FDA <c>aset&lt;'T&gt;</c> parity).</summary>
type aset<'T> = IAdaptiveSet<'T>

/// <summary>
/// An adaptive map: either a changeable source or a derived node. See
/// <see cref="IAdaptiveSet&lt;'T&gt;"/> for the view and disposal contracts.
/// </summary>
type IAdaptiveMap<'K, 'V when 'K: equality> =
  inherit IAdaptiveObject
  inherit IDisposable
  abstract member GetValue: unit -> IReadOnlyDictionary<'K, 'V>

/// <summary>An abbreviation for <see cref="IAdaptiveMap&lt;'K,'V&gt;"/> (FDA <c>amap&lt;'K,'V&gt;</c> parity).</summary>
type amap<'K, 'V when 'K: equality> = IAdaptiveMap<'K, 'V>

/// <summary>
/// Internal. Receives deltas from a set dependency. The implementation appends
/// the delta to its journal; processing happens on the next read (drain).
/// </summary>
type internal ISetDeltaSink<'T> =
  abstract member OnDeltas:
    added: 'T[] * addedCount: int * removed: 'T[] * removedCount: int -> unit

/// <summary>
/// Internal. Receives deltas from a map dependency. The implementation appends
/// the delta to its journal; processing happens on the next read (drain).
/// </summary>
type internal IMapDeltaSink<'K, 'V> =
  abstract member OnDeltas:
    setEntries: struct ('K * 'V)[] *
    setCount: int *
    removedKeys: 'K[] *
    removedCount: int ->
      unit

/// <summary>Internal. Register/unregister a set delta sink with a dependency.</summary>
type internal ISetSinkRegistry =
  abstract member AddSetSink: sink: obj -> unit
  abstract member RemoveSetSink: sink: obj -> unit

/// <summary>Internal. Register/unregister a map delta sink with a dependency.</summary>
type internal IMapSinkRegistry =
  abstract member AddMapSink: sink: obj -> unit
  abstract member RemoveMapSink: sink: obj -> unit

/// <summary>
/// An adaptive list: either a changeable source or a derived node. See
/// <see cref="IAdaptiveSet&lt;'T&gt;"/> for the view and disposal contracts.
/// Positions in list operations are 0-based and refer to the state as of the
/// previous operation in the same delta; deltas are applied in order
/// (docs/ALIST-DESIGN.md §3).
/// </summary>
type IAdaptiveList<'T> =
  inherit IAdaptiveObject
  inherit IDisposable
  abstract member GetValue: unit -> IReadOnlyList<'T>

/// <summary>An abbreviation for <see cref="IAdaptiveList&lt;'T&gt;"/> (FDA <c>alist&lt;'T&gt;</c> parity).</summary>
type alist<'T> = IAdaptiveList<'T>

/// <summary>One reusable array plus count. Node-owned; grows amortized.</summary>
[<Struct>]
type internal DeltaBuffer<'T> =
  val mutable Items: 'T[]
  val mutable Count: int
  new: items: 'T array * count: int -> DeltaBuffer<'T>
  static member internal Create: unit -> DeltaBuffer<'a>
  member internal IsEmpty: bool

/// <summary>
/// A set delta: elements added and removed since the previous delivery. The
/// buffers are transient: valid only during the delivery that received the
/// delta.
/// </summary>
[<Struct>]
type SetDelta<'T> =
  val mutable internal Adds: DeltaBuffer<'T>
  val mutable internal Rems: DeltaBuffer<'T>
  // Shared in-drain flag (a one-slot array: the drains work on struct
  // copies, so a plain field would not be visible to reentrant appends).
  // Nonzero while a drain is replaying this journal; the append-time
  // cross-kind coalescing (see journalAppendSet) is suspended then, so it
  // can never remove an entry the in-flight drain is about to process.
  val mutable internal InDrain: int[]
  internal new: adds: DeltaBuffer<'T> * rems: DeltaBuffer<'T> -> SetDelta<'T>
  static member internal Create: unit -> SetDelta<'a>
  /// <summary>Gets whether this delta contains no operations.</summary>
  member IsEmpty: bool
  member internal Clear: unit -> unit
  /// <summary>The elements added. Transient: valid during the callback only.</summary>
  member Added: Memory<'T>
  /// <summary>The elements removed. Transient: valid during the callback only.</summary>
  member Removed: Memory<'T>
  /// <summary>Appends an add operation. For <see cref="ASet.custom"/> computes.</summary>
  member Add: item: 'T -> unit
  /// <summary>Appends a remove operation. For <see cref="ASet.custom"/> computes.</summary>
  member Remove: item: 'T -> unit

/// <summary>
/// A mutable delta builder for <see cref="ASet.custom"/> computes. The compute
/// receives the current view and this builder, appends the operations that
/// describe the change since the previous call, and returns. The builder is a
/// class: appends mutate the node's pending delta directly (a struct delta
/// passed by value would be copied and lost).
/// </summary>
type SetDeltaBuilder<'T> =
  new: unit -> SetDeltaBuilder<'T>
  /// <summary>Appends an add operation.</summary>
  member Add: item: 'T -> unit
  /// <summary>Appends a remove operation.</summary>
  member Remove: item: 'T -> unit
  member internal IsEmpty: bool
  member internal Clear: unit -> unit
  member internal Adds: DeltaBuffer<'T>
  member internal Rems: DeltaBuffer<'T>
  member internal Snapshot: unit -> SetDelta<'T>

/// <summary>
/// A map delta: upserted entries and removed keys since the previous
/// delivery. The buffers are transient: valid only during the delivery that
/// received the delta.
/// </summary>
[<Struct>]
type MapDelta<'K, 'V> =
  val mutable internal Sets: DeltaBuffer<struct ('K * 'V)>
  val mutable internal Rems: DeltaBuffer<'K>
  // Shared in-drain flag; see SetDelta.InDrain.
  val mutable internal InDrain: int[]

  internal new:
    sets: DeltaBuffer<struct ('K * 'V)> * rems: DeltaBuffer<'K> ->
      MapDelta<'K, 'V>

  static member internal Create: unit -> MapDelta<'a, 'b>
  /// <summary>Gets whether this delta contains no operations.</summary>
  member IsEmpty: bool
  member internal Clear: unit -> unit
  /// <summary>The entries set (added or updated). Transient: valid during the callback only.</summary>
  member SetEntries: Memory<struct ('K * 'V)>
  /// <summary>The keys removed. Transient: valid during the callback only.</summary>
  member RemovedKeys: Memory<'K>
  /// <summary>Appends an upsert operation. For <see cref="AMap.custom"/> computes.</summary>
  member Set: key: 'K * value: 'V -> unit
  /// <summary>Appends a remove operation. For <see cref="AMap.custom"/> computes.</summary>
  member Remove: key: 'K -> unit

/// <summary>
/// A mutable delta builder for <see cref="AMap.custom"/> computes. See
/// <see cref="SetDeltaBuilder&lt;'T&gt;"/> for the protocol.
/// </summary>
type MapDeltaBuilder<'K, 'V> =
  new: unit -> MapDeltaBuilder<'K, 'V>
  /// <summary>Appends an upsert operation.</summary>
  member Set: key: 'K * value: 'V -> unit
  /// <summary>Appends a remove operation.</summary>
  member Remove: key: 'K -> unit
  member internal IsEmpty: bool
  member internal Clear: unit -> unit
  member internal Sets: DeltaBuffer<struct ('K * 'V)>
  member internal Rems: DeltaBuffer<'K>
  member internal Snapshot: unit -> MapDelta<'K, 'V>

/// <summary>The kind of a list operation (docs/ALIST-DESIGN.md §3.1).</summary>
/// <remarks>
/// <c>Clear</c> is used only in changeable-source transaction journals as a
/// marker for a full clear; it is never part of a delivered delta (the source
/// expands it into descending removes).
/// </remarks>
type ListOpKind =
  /// Insert before the element currently at <c>Position</c>; <c>Position = count</c> appends.
  | Insert = 0
  /// Remove the element currently at <c>Position</c>.
  | Remove = 1
  /// Replace the element currently at <c>Position</c>.
  | Update = 2
  /// Internal transaction-journal marker only; never delivered.
  | Clear = 3

/// <summary>
/// One list operation. Positions are 0-based and refer to the state as of the
/// previous operation in the same delta; a delta is applied in order.
/// </summary>
/// <remarks>
/// <c>Source</c> is internal machinery for multi-source nodes (0 = primary or
/// left, 1 = right); delivered deltas always carry 0.
/// </remarks>
[<Struct>]
type ListOp<'T> =
  val Kind: ListOpKind
  val Position: int
  val Value: 'T
  val Source: byte
  new: kind: ListOpKind * position: int * value: 'T * source: byte -> ListOp<'T>

/// <summary>
/// A list delta: ordered operations since the previous delivery. The buffer
/// is transient: valid only during the delivery that received the delta.
/// Order is the semantics: apply the operations sequentially
/// (docs/ALIST-DESIGN.md §3.2).
/// </summary>
[<Struct>]
type ListDelta<'T> =
  val mutable internal Ops: DeltaBuffer<ListOp<'T>>
  internal new: ops: DeltaBuffer<ListOp<'T>> -> ListDelta<'T>
  static member internal Create: unit -> ListDelta<'a>
  /// <summary>Gets whether this delta contains no operations.</summary>
  member IsEmpty: bool
  member internal Clear: unit -> unit
  /// <summary>The operations, in application order. Transient: valid during the callback only.</summary>
  member Operations: Memory<ListOp<'T>>
  /// <summary>Appends an insert operation. For <see cref="AList.custom"/> computes.</summary>
  member Insert: position: int * value: 'T -> unit
  /// <summary>Appends a remove operation. For <see cref="AList.custom"/> computes.</summary>
  member Remove: position: int -> unit
  /// <summary>Appends an update operation. For <see cref="AList.custom"/> computes.</summary>
  member Update: position: int * value: 'T -> unit

/// <summary>
/// A class-based delta builder for <see cref="AList.custom"/> computes. The
/// struct <see cref="ListDelta&lt;'T&gt;"/> is passed by value (its counter
/// would be copied); this class keeps the appends visible to the node.
/// </summary>
type ListDeltaBuilder<'T> =
  new: unit -> ListDeltaBuilder<'T>
  member internal IsEmpty: bool
  member internal Clear: unit -> unit
  member internal Snapshot: unit -> ListDelta<'T>
  /// <summary>Appends an insert operation. Positions refer to the state as of the previous operation.</summary>
  member Insert: position: int * value: 'T -> unit
  /// <summary>Appends a remove operation. Positions refer to the state as of the previous operation.</summary>
  member Remove: position: int -> unit
  /// <summary>Appends an update operation. Positions refer to the state as of the previous operation.</summary>
  member Update: position: int * value: 'T -> unit

/// <summary>Internal. Receives deltas from a list dependency.</summary>
type internal IListDeltaSink<'T> =
  abstract member OnDeltas: ops: ListOp<'T>[] * opCount: int -> unit

/// <summary>Internal. Register/unregister a list delta sink with a dependency.</summary>
type internal IListSinkRegistry =
  abstract member AddListSink: sink: obj -> unit
  abstract member RemoveListSink: sink: obj -> unit

/// <summary>
/// Registered consumers of a collection node. Passed by value to the push
/// operations, so reentrant sink growth during delivery is safe.
/// </summary>
[<NoComparison>]
[<Struct>]
/// <summary>
/// The sink list of a source. Entries are <see cref="WeakReference"/>: a
/// derived node the user dropped (and that is not observed) is collected, and
/// delivery skips its dead entry (FDA precedent: <c>WeakOutputSet</c> stores
/// <c>WeakReference&lt;IAdaptiveObject&gt;</c>, Core.fs:210-219). A live sink
/// is strongly reachable through its owner (the user, an observation, or a
/// downstream node), so delivery always resolves it.
/// </summary>
type internal SinkList =
  val mutable Sinks: WeakReference[]
  val mutable Count: int
  new: sinks: WeakReference array * count: int -> SinkList
  static member internal Create: unit -> SinkList
  member internal IsEmpty: bool

/// <summary>
/// A set with per-element reference counts: two source elements can map onto one
/// output element, and the output element disappears only when the last source
/// reference disappears.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal RefCountedSet<'T when 'T: equality> =
  val mutable Data: HashSet<'T>
  val mutable Refcounts: Dictionary<'T, int>
  new: data: HashSet<'T> * refcounts: Dictionary<'T, int> -> RefCountedSet<'T>
  static member internal Create: unit -> RefCountedSet<'T>

/// <summary>
/// State of a derived set node (map over set, filter, union). 'T is the input
/// element type (the journal holds input-coordinate deltas); 'U is the output
/// element type (the state and output deltas live in output coordinates).
/// </summary>
[<NoComparison>]
[<Struct>]
type internal SetNodeState<'T, 'U when 'U: equality> =
  val mutable Version: int64
  val mutable Sinks: SinkList
  val mutable DepVersions: int64[]
  val mutable Set: RefCountedSet<'U>
  val mutable Journal: SetDelta<'T>
  val mutable Out: SetDelta<'U>

  new:
    version: int64 *
    sinks: SinkList *
    depVersions: int64 array *
    set: RefCountedSet<'U> *
    journal: SetDelta<'T> *
    out: SetDelta<'U> ->
      SetNodeState<'T, 'U>

  static member internal Create:
    depCount: int -> SetNodeState<'a, 'b> when 'b: equality

/// <summary>
/// State of a derived map node (map over map, filter). The journal holds
/// input-coordinate deltas (source entries); the state and output deltas live in
/// output coordinates.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal MapNodeState<'K, 'V, 'U when 'K: equality> =
  val mutable Version: int64
  val mutable Sinks: SinkList
  val mutable DepVersions: int64[]
  val mutable Data: Dictionary<'K, 'U>
  val mutable Journal: MapDelta<'K, 'V>
  val mutable Out: MapDelta<'K, 'U>

  new:
    version: int64 *
    sinks: SinkList *
    depVersions: int64 array *
    data: Dictionary<'K, 'U> *
    journal: MapDelta<'K, 'V> *
    out: MapDelta<'K, 'U> ->
      MapNodeState<'K, 'V, 'U>

  static member internal Create: depCount: int -> MapNodeState<'K, 'a, 'U>

/// <summary>
/// Per-element cache entry of the <c>*A</c> nodes (mapA/chooseA/filterA,
/// docs/2026-08-05-MAPA-DESIGN.md). Holds the element's aval, its version at
/// the last force (the version read BEFORE the force: a mid-force write then
/// leaves the stored version stale, so the next scan re-forces), and its last
/// contribution to the output.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal ElementEntry<'U> =
  val mutable Aval: aval<'U voption>
  val mutable Version: int64
  val mutable Last: 'U voption

  new:
    aval: aval<'U voption> * version: int64 * last: 'U voption ->
      ElementEntry<'U>

/// <summary>
/// The binary set operation of <see cref="TwoSourceSetNode&lt;'T&gt;"/>:
/// difference (left minus right), intersection, or symmetric difference.
/// </summary>
[<Struct>]
type TwoSetOp =
  | Difference
  | Intersect
  | Xor

module internal Collections =
  /// The settled counter of a dependency: its committed version when it
  /// implements <see cref="T:Mibo.Adaptive.ICommittedVersion"/>, its plain
  /// Version otherwise (plain sources never inflate).
  val committedVersion: dep: IAdaptiveObject -> int64
  /// Grow an array to hold at least n items. Amortized O(1); array growth only.
  val ensureCapacity: arr: byref<'T array> -> n: int -> unit
  /// Append one item to a delta buffer. By value: the per-element hot path
  /// must not pass byrefs through byref parameters (measured 24 B per call).
  val bufferAppend: buffer: DeltaBuffer<'T> -> item: 'T -> DeltaBuffer<'T>

  /// Drop the entries of <paramref name="buffer" /> whose key appears in
  /// <paramref name="keys" />, preserving order (shift-compact, one pass).
  /// Linear scan for small products (zero allocation); a hash set above the
  /// threshold. The caller guarantees no drain is in flight, so every entry
  /// in the buffer is quiescent and removable.
  val coalesceDeltaKeys<'T, 'S, 'K when 'K: equality> :
    keyOfItem: ('T -> 'K) ->
    keyOfKey: ('S -> 'K) ->
    buffer: byref<DeltaBuffer<'T>> ->
    keys: 'S array ->
    keyCnt: int ->
      unit
      when 'K: equality

  /// Cancel cross-kind duplicates between a journal buffer and an incoming
  /// batch: an incoming entry with a pending opposite-kind entry of the
  /// same key drops BOTH (the element never left the derived state, so
  /// replaying the survivor alone would double its refcount and
  /// double-count a reduction). The pending buffer is compacted in place
  /// and the surviving incoming entries are appended to
  /// <paramref name="target" />. Linear for small products (zero
  /// allocation); hash sets above the threshold. The caller guarantees no
  /// drain is in flight (the InDrain flag).
  val cancelCrossKind:
    pending: byref<DeltaBuffer<'T>> ->
    incoming: 'T array ->
    incomingCnt: int ->
    target: byref<DeltaBuffer<'T>> ->
      unit
      when 'T: equality

  /// Append a delta to a set journal (called at write time by the pusher).
  /// Cross-kind duplicates are cancelled first (an add cancels a pending
  /// rem of the same element and vice versa; arrival order = append order):
  /// without this the journal can hold [add x, rem x] across two deliveries
  /// with no drain between, and the drain replays rems before adds
  /// regardless of arrival order, leaving x present although the source
  /// removed it. Suspended while a drain is in flight (the InDrain flag):
  /// the drain works on a struct copy, so a removal then could shift
  /// entries under its captured indexes and double-process them.
  val journalAppendSet:
    journal: byref<SetDelta<'T>> ->
    adds: 'T array ->
    addCnt: int ->
    rems: 'T array ->
    remCnt: int ->
      unit
      when 'T: equality

  /// Append a delta to a map journal (called at write time by the pusher).
  /// Cross-kind duplicates are coalesced first (last op wins: an incoming
  /// set supersedes a pending rem of the same key and vice versa, safe
  /// because the map-reduce mirror preserves old values). See
  /// <see cref="journalAppendSet"/> for the divergence this prevents and
  /// the InDrain suspension rule.
  val journalAppendMap:
    journal: byref<MapDelta<'K, 'V>> ->
    sets: struct ('K * 'V) array ->
    setCnt: int ->
    rems: 'K array ->
    remCnt: int ->
      unit
      when 'K: equality

  /// Append a delta to a list journal (called at write time by the pusher).
  val inline journalAppendList:
    journal: byref<ListDelta<'T>> -> ops: ListOp<'T> array -> opCnt: int -> unit

  /// Drop dead sink entries (their node was collected). Runs at the start of
  /// every delivery and on registration: swap-pop is safe here because no
  /// user code can interleave. Amortized O(1) per dead entry, zero
  /// allocation.
  val inline compactDeadSinks: sinks: byref<SinkList> -> unit
  /// Register a sink (weakly). Returns nothing; the caller decides when to
  /// unregister. One WeakReference per registration (amortized edge
  /// formation, not a hot path). Dead entries are swept on registration so
  /// the list does not accumulate between deliveries.
  val inline addSink: sinks: byref<SinkList> -> sink: obj -> unit
  /// Remove a sink by identity (matches the weak entry's target).
  val removeSink: sinks: byref<SinkList> -> sink: obj -> unit
  /// Drop all sinks (disposal): releases the downstream references.
  val inline clearSinks: sinks: byref<SinkList> -> unit

  /// Add one reference to a refcounted set. By value: per-element hot path.
  /// Returns the updated state and whether the element is newly present.
  ///
  /// Note: the F# `match dict.TryGetValue key with | true, v ->` pattern
  /// allocates 24 B per call (measured); the explicit out-param form is
  /// zero-allocation. Hot paths must use the explicit form.
  val refAdd:
    state: RefCountedSet<'T> -> item: 'T -> struct (RefCountedSet<'T> * bool)
      when 'T: equality

  /// Remove one reference from a refcounted set. By value: per-element hot
  /// path. Returns the updated state and whether the element is fully removed.
  val refRemove:
    state: RefCountedSet<'T> -> item: 'T -> struct (RefCountedSet<'T> * bool)
      when 'T: equality

  /// Push a set delta to every registered sink. The batch delivers only to
  /// the sinks registered at the start (bound captured): a sink registered
  /// reentrantly during delivery is not delivered, because its init snapshot
  /// already reflects the change (register between snapshot and load) and
  /// delivering would double-apply. Dead entries are compacted before the
  /// loop; an entry that dies mid-delivery (a GC inside user code) is
  /// skipped and compacted by the next delivery. The resolved target is
  /// rooted by the local, so a mid-delivery GC cannot collect it.
  val pushSetDelta: sinks: byref<SinkList> -> delta: SetDelta<'T> -> unit
  /// Push a map delta to every registered sink. See <see cref="pushSetDelta"/>
  /// for the dead-entry and reentrancy handling.
  val pushMapDelta: sinks: byref<SinkList> -> delta: MapDelta<'K, 'V> -> unit

  /// Push a set delta to every registered sink and record the write: the
  /// write generation advances, so version-gated readers (the *A gates, the
  /// scalar dirty caches) re-check on their next read.
  val inline pushAndBumpSet:
    ctx: GraphContext -> delta: SetDelta<'T> -> sinks: byref<SinkList> -> unit

  /// Push a map delta to every registered sink and record the write (see
  /// <see cref="pushAndBumpSet"/>).
  val inline pushAndBumpMap:
    ctx: GraphContext ->
    delta: MapDelta<'K, 'V> ->
    sinks: byref<SinkList> ->
      unit

  /// Push a list delta to every registered sink. See <see cref="pushSetDelta"/>
  /// for the dead-entry and reentrancy handling.
  val pushListDelta: sinks: byref<SinkList> -> delta: ListDelta<'T> -> unit

  /// Push a list delta to every registered sink and record the write (see
  /// <see cref="pushAndBumpSet"/>).
  val inline pushAndBumpList:
    ctx: GraphContext -> delta: ListDelta<'T> -> sinks: byref<SinkList> -> unit

  /// Drain the journal of a set node with refcounts (map over set, union):
  /// apply each pending delta to the state and collect the reduced output
  /// delta. Entries appended during processing (reentrant writes) survive.
  /// Returns the updated state and whether the state changed.
  val inline drainRefSet:
    [<InlineIfLambda>] map: ('T -> 'U voption) ->
    state: SetNodeState<'T, 'U> ->
      struct (SetNodeState<'T, 'U> * bool)
      when 'U: equality

  /// Drain the journal of a set node without refcounts (filter): plain
  /// membership. Returns the updated state and whether the state changed.
  val inline drainPlainSet:
    [<InlineIfLambda>] map: ('T -> 'T voption) ->
    state: SetNodeState<'T, 'T> ->
      struct (SetNodeState<'T, 'T> * bool)
      when 'T: equality

  /// Drain the journal of a map node: apply each pending delta to the state
  /// and collect the reduced output delta. The lambda returns ValueNone for
  /// elements to drop (filter). Returns the updated state and whether the
  /// state changed.
  val inline drainMap:
    [<InlineIfLambda>] map: ('K -> 'V -> 'U voption) ->
    state: MapNodeState<'K, 'V, 'U> ->
      struct (MapNodeState<'K, 'V, 'U> * bool)
      when 'K: equality

  /// Drain a set node and push the reduced output delta to its sinks. The
  /// byref appears only at this top-level call site (a class field address:
  /// 0 allocation).
  val inline drainSetPush:
    [<InlineIfLambda>] map: ('T -> 'U voption) ->
    state: byref<SetNodeState<'T, 'U>> ->
      unit
      when 'U: equality

  /// Drain a plain set node (filter) and push the reduced output delta.
  val inline drainPlainSetPush:
    [<InlineIfLambda>] map: ('T -> 'T voption) ->
    state: byref<SetNodeState<'T, 'T>> ->
      unit
      when 'T: equality

  /// Drain a map node and push the reduced output delta to its sinks.
  val inline drainMapPush:
    [<InlineIfLambda>] map: ('K -> 'V -> 'U voption) ->
    state: byref<MapNodeState<'K, 'V, 'U>> ->
      unit
      when 'K: equality

  /// Initial load of a refcounted set node: build the internal state from a
  /// snapshot of the source view. The node takes the snapshot and registers
  /// its sink between the snapshot and this call, so user-code writes from
  /// the mapping land in the journal instead of mutating the transient view
  /// mid-iteration.
  val inline loadRefSet:
    [<InlineIfLambda>] map: ('T -> 'U voption) ->
    snapshot: HashSet<'T> ->
    state: byref<SetNodeState<'T, 'U>> ->
      unit
      when 'U: equality

  /// Initial load of a plain set node (filter). See <see cref="loadRefSet"/>.
  val inline loadPlainSet:
    [<InlineIfLambda>] map: ('T -> 'T voption) ->
    snapshot: HashSet<'T> ->
    state: byref<SetNodeState<'T, 'T>> ->
      unit
      when 'T: equality

  /// Initial load of a map node. See <see cref="loadRefSet"/>.
  val inline loadMap:
    [<InlineIfLambda>] map: ('K -> 'V -> 'U voption) ->
    snapshot: Dictionary<'K, 'V> ->
    state: byref<MapNodeState<'K, 'V, 'U>> ->
      unit
      when 'K: equality

  /// <summary>Internal. Receives side-routed set deltas of a two-source node.</summary>
  type internal ITwoSetSinkTarget<'T> =
    abstract member OnSideDeltas:
      side: int * adds: 'T[] * addCnt: int * rems: 'T[] * remCnt: int -> unit

  /// <summary>
  /// Internal. A per-side set sink: appends the delivery to the side's journal.
  /// Two instances per two-source node (construction-time allocation only).
  /// </summary>
  type internal SideSetSink<'T> =
    internal new: target: obj * side: int -> SideSetSink<'T>
    interface ISetDeltaSink<'T>

  /// <summary>
  /// Internal. Routes a delivery to the node's side handler through a plain
  /// interface call (a stored multi-arg closure would invoke curried,
  /// allocating intermediate closures per delivery). The deltas cross as
  /// <c>obj</c> and are unboxed once per delivery by the node (zero
  /// allocation; arrays are reference types).
  /// </summary>
  type internal ISideMapSinkTarget =
    abstract member OnSideDeltas:
      side: int * sets: obj * setCnt: int * rems: obj * remCnt: int -> unit

  type internal SideMapSink<'K, 'V> =
    internal new: target: ISideMapSinkTarget * side: int -> SideMapSink<'K, 'V>
    interface IMapDeltaSink<'K, 'V>

  /// <summary>Internal. State of a two-source set node.</summary>
  [<NoComparison>]
  [<Struct>]
  type internal TwoSetState<'T when 'T: equality> =
    val mutable Version: int64
    val mutable Sinks: SinkList
    val mutable DepVersions: int64[]
    val mutable Left: RefCountedSet<'T>
    val mutable Right: RefCountedSet<'T>
    val mutable Out: HashSet<'T>
    val mutable JournalL: SetDelta<'T>
    val mutable JournalR: SetDelta<'T>
    val mutable OutDelta: SetDelta<'T>
    // Reused scratch for the net-delta post-pass (construction-time
    // allocation only; zero steady-state allocation).
    val mutable Scratch: HashSet<'T>

    new:
      version: int64 *
      sinks: SinkList *
      depVersions: int64 array *
      left: RefCountedSet<'T> *
      right: RefCountedSet<'T> *
      out: HashSet<'T> *
      journalL: SetDelta<'T> *
      journalR: SetDelta<'T> *
      outDelta: SetDelta<'T> *
      scratch: HashSet<'T> ->
        TwoSetState<'T>

    static member internal Create: depCount: int -> TwoSetState<'T>

  /// <summary>
  /// Process one side's journal of a two-source set node. By value: the hot
  /// per-element path must not pass byrefs through byref parameters (measured
  /// 24 B per call). Returns the updated state and whether the output changed.
  /// </summary>
  val processTwoSide:
    op: TwoSetOp ->
    side: int ->
    s: TwoSetState<'T> ->
      struct (TwoSetState<'T> * bool)
      when 'T: equality

  /// <summary>
  /// Net-delta post-pass for the two-source set producers: a batch must not
  /// carry the same element in both adds and rems (consumers apply the
  /// buffers in either order; a same-element pair would diverge). For a
  /// refcounted set an add is only emitted when the element was absent, so a
  /// same-element add+remove in one batch always nets to nothing: drop both.
  /// By value, like the drains: a byref to this generic struct allocates
  /// (measured 104 B per batch).
  /// </summary>
  val inline netifyTwoSetDelta:
    s: TwoSetState<'T> -> TwoSetState<'T> when 'T: equality

  /// <summary>Drain both journals of a two-source set node. Returns the updated state and whether the output changed.</summary>
  val inline drainTwoSet:
    op: TwoSetOp -> s: TwoSetState<'T> -> struct (TwoSetState<'T> * bool)
      when 'T: equality

  /// <summary>
  /// Drain a two-source set node and push the reduced output delta to its
  /// sinks. The byref appears only at this top-level call site (a class
  /// field address: 0 allocation).
  /// </summary>
  val inline drainTwoSetPush:
    op: TwoSetOp -> state: byref<TwoSetState<'T>> -> unit when 'T: equality

  /// <summary>
  /// The concrete HashSet view of a set node when available (the hot path,
  /// zero allocation); constant nodes hold FrozenSets, so a foreign view is
  /// materialized once.
  /// </summary>
  val inline asHashSet: view: IReadOnlySet<'T> -> HashSet<'T>

  /// <summary>
  /// The concrete Dictionary view of a map node when available (the hot
  /// path, zero allocation); constant nodes hold FrozenDictionaries, so a
  /// foreign view is materialized once.
  /// </summary>
  val inline asDictionary:
    view: IReadOnlyDictionary<'K, 'V> -> Dictionary<'K, 'V> when 'K: equality

  /// <summary>Initial load of a two-source set node: build the state from both source views.</summary>
  val loadTwoSet:
    op: TwoSetOp ->
    left: IAdaptiveSet<'T> ->
    right: IAdaptiveSet<'T> ->
    state: byref<TwoSetState<'T>> ->
      unit
      when 'T: equality

  /// <summary>Internal. State of a choose2 map node.</summary>
  [<NoComparison>]
  [<Struct>]
  type internal Choose2State<'K, 'V1, 'V2, 'V3 when 'K: equality> =
    val mutable Version: int64
    val mutable Sinks: SinkList
    val mutable DepVersions: int64[]
    val mutable Sides: Dictionary<'K, struct ('V1 voption * 'V2 voption)>
    val mutable Out: Dictionary<'K, 'V3>
    val mutable JournalL: MapDelta<'K, 'V1>
    val mutable JournalR: MapDelta<'K, 'V2>
    val mutable OutDelta: MapDelta<'K, 'V3>
    // Reused scratch for the net-delta post-pass (construction-time
    // allocation only; zero steady-state allocation).
    val mutable Scratch: HashSet<'K>
    val mutable Scratch2: HashSet<'K>

    new:
      version: int64 *
      sinks: SinkList *
      depVersions: int64 array *
      sides: Dictionary<'K, struct ('V1 voption * 'V2 voption)> *
      out: Dictionary<'K, 'V3> *
      journalL: MapDelta<'K, 'V1> *
      journalR: MapDelta<'K, 'V2> *
      outDelta: MapDelta<'K, 'V3> *
      scratch: HashSet<'K> *
      scratch2: HashSet<'K> ->
        Choose2State<'K, 'V1, 'V2, 'V3>

    static member internal Create:
      depCount: int -> Choose2State<'K, 'V1, 'V2, 'V3>

  /// <summary>
  /// Apply one output transition of a choose2 drain: compare with the stored
  /// output, emit the delta (with equal-value elision), update the output.
  /// By value: the hot per-element path must not pass byrefs through byref
  /// parameters (measured 24 B per call).
  /// </summary>
  val applyChoose2Out:
    s: Choose2State<'K, 'V1, 'V2, 'V3> ->
    k: 'K ->
    newOut: 'V3 voption ->
      struct (Choose2State<'K, 'V1, 'V2, 'V3> * bool)
      when 'K: equality

  /// <summary>
  /// Process one side's journal of a choose2 node. The mapping is called only
  /// when at least one side has a value (FDA parity). Returns the updated state
  /// and whether the output changed.
  /// </summary>
  val inline processChoose2Side:
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
    side: int ->
    s: Choose2State<'K, 'V1, 'V2, 'V3> ->
      struct (Choose2State<'K, 'V1, 'V2, 'V3> * bool)
      when 'K: equality

  /// <summary>
  /// Net-delta post-pass for choose2 producers: a batch must not carry the
  /// same key in both sets and rems. Both sides can touch one key in one
  /// batch (Set k then Rem k, or Rem k then Set k); the final membership
  /// (state.Out) decides the net: present -> keep the sets, drop the rems;
  /// absent -> keep the rems, drop the sets.
  /// </summary>
  val inline netifyChoose2Delta:
    state: byref<Choose2State<'K, 'V1, 'V2, 'V3>> -> unit when 'K: equality

  /// <summary>Drain both journals of a choose2 node. Returns the updated state and whether the output changed.</summary>
  val inline drainChoose2:
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
    s: Choose2State<'K, 'V1, 'V2, 'V3> ->
      struct (Choose2State<'K, 'V1, 'V2, 'V3> * bool)
      when 'K: equality

  /// <summary>
  /// Drain a choose2 node and push the reduced output delta to its sinks.
  /// </summary>
  val inline drainChoose2Push:
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
    state: byref<Choose2State<'K, 'V1, 'V2, 'V3>> ->
      unit
      when 'K: equality

  /// <summary>Initial load of a choose2 node: merge both source snapshots through the mapping.</summary>
  val inline loadChoose2:
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
    leftSnapshot: Dictionary<'K, 'V1> ->
    rightSnapshot: Dictionary<'K, 'V2> ->
    state: byref<Choose2State<'K, 'V1, 'V2, 'V3>> ->
      unit
      when 'K: equality

  /// <summary>
  /// Replace the state of a plain set node with <paramref name="next"/> and
  /// collect the diff as the output delta. Returns whether anything changed.
  /// The removals are collected first: mutating a HashSet while iterating it is
  /// undefined.
  /// </summary>
  val rebuildSetDiff:
    next: HashSet<'T> -> state: byref<SetNodeState<'T, 'T>> -> bool
      when 'T: equality

  /// <summary>
  /// Replace the state of a map node with <paramref name="next"/> and collect
  /// the diff as the output delta (equal values elided). Returns whether
  /// anything changed. The removals are collected first: mutating a Dictionary
  /// while iterating it is undefined.
  /// </summary>
  val rebuildMapDiff:
    next: Dictionary<'K, 'V> -> state: byref<MapNodeState<'K, 'V, 'V>> -> bool
      when 'K: equality

  /// <summary>
  /// Replace the state of a list node with <paramref name="next"/> and
  /// collect the positional diff as the output delta (prefix/suffix, the
  /// <c>ChangeableList.ApplyDiff</c> algorithm). Returns whether anything
  /// changed. The ops are appended via the public <see cref="ListDelta"/>
  /// helpers (application order: removals then inserts for the structural
  /// case, updates in place for the equal-count case).
  /// </summary>
  val rebuildListDiff:
    next: IReadOnlyList<'T> ->
    data: ResizeArray<'T> ->
    out: byref<ListDelta<'T>> ->
      bool

  /// <summary>
  /// Internal. One source element's contribution to a collect node: the inner
  /// adaptive set, its last-seen version, the current content, the pending
  /// journal, and the registered sink. A struct so the shared operations can
  /// address its journal byref; the dictionary holds the authoritative copy.
  /// </summary>
  [<NoComparison>]
  [<Struct>]
  type internal CollectEntry<'U when 'U: equality> =
    val mutable Node: IAdaptiveSet<'U>
    val mutable Version: int64
    val mutable Content: HashSet<'U>
    val mutable Journal: SetDelta<'U>
    val mutable Sink: obj
    new: node: IAdaptiveSet<'U> -> CollectEntry<'U>

  /// <summary>Internal. Receives the side-routed deltas of one inner set.</summary>
  type internal ICollectTarget<'T, 'U> =
    abstract member OnInnerDeltas:
      key: 'T * adds: 'U[] * addCnt: int * rems: 'U[] * remCnt: int -> unit

  /// <summary>
  /// Internal. A per-element sink: routes an inner set's delivery to the
  /// entry of its source element. Per-element allocation (amortized edge
  /// formation; zero steady-state allocation).
  /// </summary>
  type internal CollectSink<'T, 'U> =
    internal new:
      target: ICollectTarget<'T, 'U> * key: 'T -> CollectSink<'T, 'U>

    interface ISetDeltaSink<'U>

  /// <summary>Internal. State of a collect node (PLAN.md Section 7.4).</summary>
  [<NoComparison>]
  [<Struct>]
  type internal CollectState<'T, 'U when 'T: equality and 'U: equality> =
    val mutable Version: int64
    val mutable Sinks: SinkList
    val mutable DepVersions: int64[]
    val mutable Journal: SetDelta<'T>
    val mutable Inner: Dictionary<'T, CollectEntry<'U>>
    val mutable Global: RefCountedSet<'U>
    val mutable OutDelta: SetDelta<'U>
    // Reused scratch for the net-delta pass: prior presence of every
    // output element touched this batch (construction-time allocation
    // only; zero steady-state allocation).
    val mutable Scratch: Dictionary<'U, bool>

    new:
      version: int64 *
      sinks: SinkList *
      depVersions: int64 array *
      journal: SetDelta<'T> *
      inner: Dictionary<'T, CollectEntry<'U>> *
      counts: RefCountedSet<'U> *
      outDelta: SetDelta<'U> *
      scratch: Dictionary<'U, bool> ->
        CollectState<'T, 'U>

    static member internal Create: depCount: int -> CollectState<'T, 'U>

  /// <summary>
  /// Drain a collect node: process the source journal (removed elements drop
  /// their contribution and unregister their inner sink; added elements create
  /// an entry and load the inner content) and then every entry journal. By
  /// value: the per-element hot path must not pass byrefs through byref
  /// parameters. Returns the updated state and whether the output changed.
  /// </summary>
  val inline drainCollect:
    target: ICollectTarget<'T, 'U> ->
    mapping: ('T -> IAdaptiveSet<'U>) ->
    s: CollectState<'T, 'U> ->
      struct (CollectState<'T, 'U> * bool)
      when 'T: equality and 'U: equality

  /// <summary>
  /// Drain a collect node and push the reduced output delta to its sinks.
  /// The byref appears
  /// only at this top-level call site (a class field address: 0 allocation).
  /// </summary>
  val inline drainCollectPush:
    target: ICollectTarget<'T, 'U> ->
    mapping: ('T -> IAdaptiveSet<'U>) ->
    state: byref<CollectState<'T, 'U>> ->
      unit
      when 'T: equality and 'U: equality

  /// <summary>
  /// Internal. State of a bind node over a scalar value (PLAN.md Section 7.4):
  /// one inner set, swapped when the value changes. The content set is the
  /// output (a single contribution needs no refcounts).
  /// </summary>
  [<NoComparison>]
  [<Struct>]
  type internal BindSetState<'U when 'U: equality> =
    val mutable Version: int64
    val mutable Sinks: SinkList
    val mutable DepVersions: int64[]
    val mutable Journal: SetDelta<'U>
    val mutable Data: HashSet<'U>
    val mutable OutDelta: SetDelta<'U>

    new:
      version: int64 *
      sinks: SinkList *
      depVersions: int64 array *
      journal: SetDelta<'U> *
      data: HashSet<'U> *
      outDelta: SetDelta<'U> ->
        BindSetState<'U>

    static member internal Create: depCount: int -> BindSetState<'U>

  /// <summary>
  /// Drain a bind set node: apply the inner journal to the output. By value:
  /// the per-element hot path must not pass byrefs through byref parameters.
  /// Returns the updated state and whether the output changed.
  /// </summary>
  val inline drainBindSet:
    s: BindSetState<'U> -> struct (BindSetState<'U> * bool) when 'U: equality

  /// <summary>
  /// Drain a bind set node and push the reduced output delta to its sinks.
  /// The byref appears
  /// only at this top-level call site (a class field address: 0 allocation).
  /// </summary>
  val inline drainBindSetPush:
    state: byref<BindSetState<'U>> -> unit when 'U: equality

  /// <summary>
  /// Internal. State of a bind map node over a scalar value (PLAN.md Section
  /// 7.4): one inner map, swapped when the value changes.
  /// </summary>
  [<NoComparison>]
  [<Struct>]
  type internal BindMapState<'K, 'V when 'K: equality> =
    val mutable Version: int64
    val mutable Sinks: SinkList
    val mutable DepVersions: int64[]
    val mutable Journal: MapDelta<'K, 'V>
    val mutable Data: Dictionary<'K, 'V>
    val mutable OutDelta: MapDelta<'K, 'V>

    new:
      version: int64 *
      sinks: SinkList *
      depVersions: int64 array *
      journal: MapDelta<'K, 'V> *
      data: Dictionary<'K, 'V> *
      outDelta: MapDelta<'K, 'V> ->
        BindMapState<'K, 'V>

    static member internal Create: depCount: int -> BindMapState<'K, 'V>

  /// <summary>
  /// Drain a bind map node: apply the inner journal to the output (equal
  /// values elided defensively; the boundary already emits effective deltas).
  /// By value: the per-element hot path must not pass byrefs through byref
  /// parameters. Returns the updated state and whether the output changed.
  /// </summary>
  val inline drainBindMap:
    s: BindMapState<'K, 'V> -> struct (BindMapState<'K, 'V> * bool)
      when 'K: equality

  /// <summary>
  /// Drain a bind map node and push the reduced output delta to its sinks.
  /// The byref appears
  /// only at this top-level call site (a class field address: 0 allocation).
  /// </summary>
  val inline drainBindMapPush:
    state: byref<BindMapState<'K, 'V>> -> unit when 'K: equality
