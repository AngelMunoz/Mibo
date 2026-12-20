namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Threading
open System.Text.Json.Serialization

/// Internal. One pending posted operation on a changeable set: an element
/// add/remove, or a full replace (the op carries the whole new content).
[<NoComparison>]
[<Struct>]
type internal SetPostOp<'T> =
  | Add of item: 'T
  | Remove of item: 'T
  | Replace of content: seq<'T>

/// Internal. One pending posted operation on a changeable map.
[<NoComparison>]
[<Struct>]
type internal MapPostOp<'K, 'V> =
  | AddOrUpdate of key: 'K * value: 'V
  | Remove of key: 'K
  | Replace of content: seq<'K * 'V>

/// Internal. One pending posted operation on a changeable list. Insert with
/// position -1 appends at the replay-time end of the batch.
[<NoComparison>]
[<Struct>]
type internal ListPostOp<'T> =
  | Insert of position: int * value: 'T
  | RemoveAt of position: int
  | UpdateAt of position: int * value: 'T
  | RemoveValue of value: 'T
  | Replace of content: seq<'T>

/// Internal. Capacity of a per-node posted-op ring. A producer spins when
/// the ring is full; the owner drains at its next graph operation or pump.
module internal PostedOps =
  [<Literal>]
  val RingCapacity: int = 1024

/// <summary>
/// Internal. Bounded multi-producer, single-consumer ring of pending posted
/// operations for one changeable node. Preallocated; a post allocates
/// nothing. The sequence-number discipline is identical to PostRing (PLAN.md
/// §7.3): a producer claims a slot by CAS on the head, writes the payload,
/// and publishes it with a release write of the slot sequence; the owner
/// consumes by sequence number and advances the tail. A slot is reused only
/// after the owner consumed it, so a live slot is never read and written
/// concurrently: posted operations cannot tear.
/// </summary>
/// <remarks>
/// Full-ring policy matches PostRing: the producer spins with bounded backoff
/// until the owner drains. A post blocks rather than drop; the owner drains
/// at its next graph operation or at <c>Posting.pump</c>.
/// </remarks>
[<AllowNullLiteral>]
type internal PostedOpRing<'P> =
  internal new: capacity: int -> PostedOpRing<'P>
  /// Enqueue one op. Spins until a slot is free. Called by any thread.
  member internal Enqueue: payload: 'P -> unit
  /// Dequeue one op, or none when empty. Called by the owner thread only.
  member internal TryDequeue: unit -> 'P voption

/// <summary>
/// A changeable set: the writable source of an adaptive set. Reads and writes
/// are confined to the owner thread.
/// </summary>
/// <remarks>
/// <para>
/// Writes inside a <c>Transaction.run</c> are journaled in order and applied at
/// commit as one net delta: adds and removes of the same element in one batch
/// cancel, and the last write wins. Reads inside a transaction see the
/// pre-transaction state.
/// </para>
/// <para>
/// <c>GetValue</c> returns a transient view of the internal state, valid only
/// until the next write. <c>CSet.force</c> materializes an immutable snapshot.
/// </para>
/// </remarks>
// Round-trips the node through System.Text.Json as its bare element array (see
// ChangeableConverterFactory).
[<JsonConverter(typeof<ChangeableConverterFactory>)>]
type ChangeableSet<'T> =
  new: initial: 'T seq -> ChangeableSet<'T>
  /// <summary>Replaces the whole set. Supersedes the whole batch inside a
  /// transaction (later writes of the batch are discarded; matches the
  /// list, docs/ALIST-DESIGN.md §3.3).</summary>
  member Set: newValue: 'T seq -> unit
  /// <summary>
  /// Replaces the whole set and returns whether the content changed (FDA
  /// <c>cset.UpdateTo</c> parity). Inside an active transaction with pending
  /// writes, compares against the pending set instead of the committed set.
  /// An equal target marks nothing.
  /// </summary>
  member UpdateTo: target: 'T seq -> bool
  /// <summary>Adds an element. No-op when already present.</summary>
  member Add: item: 'T -> unit
  /// <summary>Removes an element. No-op when absent.</summary>
  member Remove: item: 'T -> unit
  /// <summary>
  /// Posts an add. Safe from any thread: the operation is queued and
  /// returns immediately. The owner thread applies the queued operations at
  /// the next graph operation (reads and writes auto-drain) or at
  /// <c>Posting.pump</c>, as one batch: one net delta, one notification
  /// delivery, and a burst is coalesced into a single handoff.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CSet.postAdd item items
  /// // owner thread: the next read applies the post automatically
  /// let view = ASet.force items
  /// </code>
  /// </example>
  member PostAdd: item: 'T -> unit
  /// <summary>
  /// Posts a remove. Safe from any thread. See <see cref="PostAdd"/> for
  /// the application contract.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CSet.postRemove item items
  /// </code>
  /// </example>
  member PostRemove: item: 'T -> unit
  /// <summary>
  /// Posts a full replace. Safe from any thread. See <see cref="PostAdd"/>
  /// for the application contract; a posted replace supersedes the other
  /// ops of the same pending batch (the transaction semantics of
  /// <see cref="Set"/>).
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CSet.postSet (Set.ofList [ 1; 2; 3 ]) items
  /// </code>
  /// </example>
  member PostSet: newValue: 'T seq -> unit
  interface ICommit
  interface IAdaptiveSet<'T>
  interface IDisposable
  /// Internal. Number of registered derived sinks (tests).
  member internal SinkCount: int
  interface ISetSinkRegistry
  interface IPostSource

/// <summary>
/// A changeable map: the writable source of an adaptive map. Reads and writes
/// are confined to the owner thread. See <see cref="ChangeableSet&lt;'T&gt;"/>
/// for the transaction and view contracts.
/// </summary>
// Round-trips the node through System.Text.Json as its bare JSON object (see
// ChangeableConverterFactory).
[<JsonConverter(typeof<ChangeableConverterFactory>)>]
type ChangeableMap<'K, 'V when 'K: equality> =
  new: initial: ('K * 'V) seq -> ChangeableMap<'K, 'V>
  /// <summary>Adds or updates an entry. No-op when the value is unchanged.</summary>
  member AddOrUpdate: key: 'K -> valueToSet: 'V -> unit
  /// <summary>Removes an entry. No-op when absent.</summary>
  member Remove: key: 'K -> unit
  /// <summary>Replaces the whole map. Supersedes the whole batch inside a
  /// transaction (later writes of the batch are discarded; matches the
  /// list, docs/ALIST-DESIGN.md §3.3).</summary>
  member Set: newValue: ('K * 'V) seq -> unit
  /// <summary>
  /// Replaces the whole map and returns whether the content changed (FDA
  /// <c>cmap.UpdateTo</c> parity; deviation: FDA merges with init/update, we
  /// replace, matching <see cref="Set"/>). Inside an active transaction with
  /// pending writes, compares against the pending map instead of the committed
  /// map. An equal target marks nothing.
  /// </summary>
  member UpdateTo: target: ('K * 'V) seq -> bool
  /// <summary>
  /// Posts an add or update. Safe from any thread: the operation is queued
  /// and returns immediately. The owner thread applies the queued
  /// operations at the next graph operation (reads and writes auto-drain)
  /// or at <c>Posting.pump</c>, as one batch: one net delta, one
  /// notification delivery, and a burst is coalesced into a single handoff.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CMap.postAddOrUpdate key value map
  /// // owner thread: the next read applies the post automatically
  /// let view = AMap.force map
  /// </code>
  /// </example>
  member PostAddOrUpdate: key: 'K -> valueToSet: 'V -> unit
  /// <summary>
  /// Posts a remove. Safe from any thread. See <see cref="PostAddOrUpdate"/>
  /// for the application contract.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CMap.postRemove key map
  /// </code>
  /// </example>
  member PostRemove: key: 'K -> unit
  /// <summary>
  /// Posts a full replace. Safe from any thread. See
  /// <see cref="PostAddOrUpdate"/> for the application contract; a posted
  /// replace supersedes the other ops of the same pending batch (the
  /// transaction semantics of <see cref="Set"/>).
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CMap.postSet (Map.toSeq (Map.ofList [ 1, "a" ])) map
  /// </code>
  /// </example>
  member PostSet: newValue: ('K * 'V) seq -> unit
  /// <summary>
  /// Posts a clear (a full replace with the empty map). Safe from any
  /// thread. See <see cref="PostAddOrUpdate"/> for the application
  /// contract.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CMap.postClear map
  /// </code>
  /// </example>
  member PostClear: unit -> unit
  interface ICommit
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  /// Internal. Number of registered derived sinks (tests).
  member internal SinkCount: int
  interface IMapSinkRegistry
  interface IPostSource

/// <summary>An abbreviation for <see cref="ChangeableSet&lt;'T&gt;"/> (FDA <c>cset&lt;'T&gt;</c> parity).</summary>
type cset<'T> = ChangeableSet<'T>
/// <summary>An abbreviation for <see cref="ChangeableMap&lt;'K,'V&gt;"/> (FDA <c>cmap&lt;'K,'V&gt;</c> parity).</summary>
type cmap<'K, 'V when 'K: equality> = ChangeableMap<'K, 'V>

/// <summary>
/// A changeable list: the writable source of an adaptive list. Reads and writes
/// are confined to the owner thread. See <see cref="ChangeableSet&lt;'T&gt;"/>
/// for the view, transaction, and disposal contracts.
/// </summary>
/// <remarks>
/// <para>
/// Positions are 0-based and refer to the list as of the previous operation of
/// the same batch. A full replace (<see cref="Set"/>) inside a transaction is
/// last-wins over the whole batch: it supersedes all other writes of the batch
/// (docs/ALIST-DESIGN.md §3.3). Reads inside a transaction see the
/// pre-transaction list, so positions inside a transaction refer to the
/// pre-transaction list.
/// </para>
/// <para>
/// <c>GetValue</c> returns a transient view of the internal list, valid only
/// until the next write. <c>CList.force</c> materializes an immutable array
/// snapshot.
/// </para>
/// </remarks>
// Round-trips the node through System.Text.Json as its bare element array (see
// ChangeableConverterFactory).
[<JsonConverter(typeof<ChangeableConverterFactory>)>]
type ChangeableList<'T> =
  new: initial: 'T seq -> ChangeableList<'T>
  /// <summary>Appends an element at the end of the list.</summary>
  member Append: value: 'T -> unit
  /// <summary>Inserts an element at the start of the list.</summary>
  member Prepend: value: 'T -> unit
  /// <summary>
  /// Inserts an element before the element currently at <c>position</c>.
  /// <c>position = Count</c> appends. Throws when out of range.
  /// </summary>
  member InsertAt: position: int * value: 'T -> unit
  /// <summary>Removes the element currently at <c>position</c>. Throws when out of range.</summary>
  member RemoveAt: position: int -> unit
  /// <summary>
  /// Replaces the element currently at <c>position</c>. No-op when the value
  /// is equal (equality at the source). Throws when out of range.
  /// </summary>
  member UpdateAt: position: int * value: 'T -> unit
  /// <summary>Removes the first occurrence of the value. No-op when absent. O(n) write-time scan.</summary>
  member Remove: value: 'T -> unit
  /// <summary>Removes all elements. The delta carries descending removes.</summary>
  member Clear: unit -> unit
  /// <summary>
  /// Replaces the whole list (prefix/suffix-trim diff). Last-wins over the
  /// whole batch inside a transaction: it supersedes all other writes of the
  /// batch (docs/ALIST-DESIGN.md §3.3).
  /// </summary>
  member Set: newValues: 'T seq -> unit
  /// <summary>
  /// Replaces the whole list and returns whether the content changed (FDA
  /// <c>clist.UpdateTo</c> parity). Inside an active transaction with pending
  /// writes, compares against the pending list instead of the committed list.
  /// An equal target marks nothing.
  /// </summary>
  member UpdateTo: target: 'T array -> bool
  /// <summary>
  /// Posts an append. Safe from any thread: the operation is queued and
  /// returns immediately. The owner thread applies the queued operations at
  /// the next graph operation (reads and writes auto-drain) or at
  /// <c>Posting.pump</c>, as one batch: one delta, one notification
  /// delivery, and a burst is coalesced into a single handoff. Positions of
  /// the batch refer to the state built by its earlier ops.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postAppend item items
  /// // owner thread: the next read applies the post automatically
  /// let view = AList.force items
  /// </code>
  /// </example>
  member PostAppend: value: 'T -> unit
  /// <summary>
  /// Posts an insert at the start. Safe from any thread. See
  /// <see cref="PostAppend"/> for the application contract.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postPrepend item items
  /// </code>
  /// </example>
  member PostPrepend: value: 'T -> unit
  /// <summary>
  /// Posts an insert before the element currently at the position. Safe
  /// from any thread. See <see cref="PostAppend"/> for the application
  /// contract; the position is validated when the batch applies and refers
  /// to the state built by the earlier ops of the batch.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postInsertAt 0 item items
  /// </code>
  /// </example>
  member PostInsertAt: position: int * value: 'T -> unit
  /// <summary>
  /// Posts a remove at the position. Safe from any thread. See
  /// <see cref="PostAppend"/> for the application contract; the position is
  /// validated when the batch applies.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postRemoveAt 0 items
  /// </code>
  /// </example>
  member PostRemoveAt: position: int -> unit
  /// <summary>
  /// Posts a replace at the position. Safe from any thread. See
  /// <see cref="PostAppend"/> for the application contract; the position is
  /// validated when the batch applies.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postUpdateAt 0 item items
  /// </code>
  /// </example>
  member PostUpdateAt: position: int * value: 'T -> unit
  /// <summary>
  /// Posts a remove of the first occurrence of the value. Safe from any
  /// thread. See <see cref="PostAppend"/> for the application contract; the
  /// scan runs when the batch applies.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postRemove item items
  /// </code>
  /// </example>
  member PostRemove: value: 'T -> unit
  /// <summary>
  /// Posts a clear. Safe from any thread. See <see cref="PostAppend"/> for
  /// the application contract.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postClear items
  /// </code>
  /// </example>
  member PostClear: unit -> unit
  /// <summary>
  /// Posts a full replace. Safe from any thread. See <see cref="PostAppend"/>
  /// for the application contract; a posted replace supersedes the other ops
  /// of the same pending batch (the transaction semantics of <see cref="Set"/>).
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postSet [ 1; 2; 3 ] items
  /// </code>
  /// </example>
  member PostSet: newValues: 'T seq -> unit
  /// <summary>Gets the number of elements.</summary>
  member Count: int
  /// <summary>Gets whether the list is empty.</summary>
  member IsEmpty: bool
  /// <summary>Gets the element at the given position.</summary>
  member Item: position: int -> 'T with get
  /// <summary>Gets the element at the given position, or <c>ValueNone</c> when out of range.</summary>
  member TryGet: position: int -> 'T voption
  interface ICommit
  interface IAdaptiveList<'T>
  interface IDisposable
  /// Internal. Number of registered derived sinks (tests).
  member internal SinkCount: int
  interface IListSinkRegistry
  interface IPostSource

/// <summary>An abbreviation for <see cref="ChangeableList&lt;'T&gt;"/> (FDA <c>clist&lt;'T&gt;</c> parity).</summary>
type clist<'T> = ChangeableList<'T>
