namespace Mibo.Adaptive

open System
open System.Collections.Generic

/// <summary>
/// A constant list: the content is fixed but computed lazily, once, at first
/// read (FDA parity: the create function runs at most once).
/// </summary>
type ConstantList<'T> =
  new: [<InlineIfLambda>] create: (unit -> 'T array) -> ConstantList<'T>
  interface IAdaptiveList<'T>
  interface IDisposable

/// <summary>
/// Maps every element of a list (or chooses/filters, when the mapping returns
/// <c>ValueNone</c> to drop an element).
/// </summary>
/// <remarks>
/// The output is the subsequence of input elements that survive the mapping.
/// The node keeps the input position of every output element in a sorted
/// array parallel to the output; the output position of an input element is
/// the index of its stored input position (binary search). Inserts and
/// removes shift the stored positions after the change point (tail fixup,
/// O(k), same class as the output array's own memmove). An update on a
/// non-surviving element that now passes the mapping inserts it into the
/// output; an update on a surviving element that now fails removes it (FDA
/// choose semantics, docs/ALIST-DESIGN.md §3.4).
/// </remarks>
type FilterMapListNode<'T, 'U> =
  new:
    source: IAdaptiveList<'T> *
    [<InlineIfLambda>] mapping: (int -> 'T -> 'U voption) ->
      FilterMapListNode<'T, 'U>

  interface IListDeltaSink<'T>
  interface IAdaptiveList<'U>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// The concatenation of two lists. Ops from both sources share one journal in
/// arrival order with a source tag: cross-source order matters, because a right
/// op's absolute output position depends on <c>leftCount</c> at its application
/// point (docs/ALIST-DESIGN.md §3.4).
/// </summary>
type AppendListNode<'T> =
  new: left: IAdaptiveList<'T> * right: IAdaptiveList<'T> -> AppendListNode<'T>
  interface IListDeltaSink<'T>
  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// An adaptive list whose content is driven by a compute function (FDA
/// <c>AList.custom</c> parity, MAPA-DESIGN §1.3). The compute receives the
/// current view and a delta builder; it appends the operations that describe
/// the change since the previous call (consuming its own event queue, for
/// example). Called on every read (poll), like <see cref="CustomSetNode"/>.
/// </summary>
type CustomListNode<'T when 'T: equality> =
  new:
    [<InlineIfLambda>] compute:
      (IReadOnlyList<'T> -> ListDeltaBuilder<'T> -> unit) ->
      CustomListNode<'T>

  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// An adaptive set of a list's elements, deduplicated (FDA
/// <c>AList.toASet</c> parity). The list deltas are converted to set deltas
/// with a per-value occurrence count: an element leaves the output only when
/// its last occurrence leaves. The mirror is aligned with the input positions.
/// </summary>
type ToSetListNode<'T when 'T: equality> =
  new: source: IAdaptiveList<'T> -> ToSetListNode<'T>
  interface IListDeltaSink<'T>
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive list of a set's elements (FDA <c>AList.ofASet</c> parity, poll
/// node). The order is the set's iteration order, stable while the set does
/// not change. The set is re-read on every read (dependency registration); the
/// rebuild and the positional diff run only when the set's version moved, so
/// clean reads allocate nothing (library invariant 5).
/// </summary>
type SetToListNode<'T when 'T: equality> =
  new: source: IAdaptiveSet<'T> -> SetToListNode<'T>
  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// An adaptive list bound to a scalar value (FDA <c>AList.bind</c> parity):
/// <c>mapping value</c> selects the inner list; when the value or the inner
/// list changes, the output is rebuilt and the positional diff is emitted.
/// The mapping runs only when the value changed. Rebuild-on-change semantics:
/// the deltas are full replaces (the inner list's own deltas are not streamed).
/// </summary>
type BindListNode<'T, 'U> =
  new:
    value: IAdaptiveValue<'T> *
    [<InlineIfLambda>] mapping: ('T -> IAdaptiveList<'U>) ->
      BindListNode<'T, 'U>

  interface IAdaptiveList<'U>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// Concatenates a fixed sequence of lists (FDA <c>AList.concat</c> parity,
/// poll node). Every read re-reads all inner lists (dependency registration);
/// the rebuild and the positional diff run only when any inner list's version
/// moved, so clean reads allocate nothing (library invariant 5).
/// </summary>
type ConcatListNode<'T> =
  new: sources: IAdaptiveList<'T> array -> ConcatListNode<'T>
  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// An adaptive list over an adaptive value of a sequence (FDA
/// <c>AList.ofAVal</c> parity). Every change of the value replaces the whole
/// state and emits the positional diff as the delta. Poll model: the value is
/// re-read on every read; the diff runs only when its version moved.
/// </summary>
type OfAvalListNode<'T, 'S when 'S :> seq<'T>> =
  new: value: IAdaptiveValue<'S> -> OfAvalListNode<'T, 'S>
  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// A poll node that rebuilds its output from the source and emits the
/// positional diff (the gap-sheet poll-node strategy for rev, sort, pairwise).
/// The source is re-read on every read. Rebuild-on-every-read is deliberate:
/// the <c>build</c> function may read additional adaptive inputs (the
/// <c>subA</c>/<c>takeA</c>/<c>skipA</c> bounds do), so a source-version gate
/// would be unsound — a change to an external input would be missed. Nodes
/// whose output is a pure function of the source only (e.g. the dedicated
/// <c>SubListNode</c>) use the gated pattern instead, holding invariant 5 on
/// clean reads.
/// </summary>
type PollListSourceNode<'T, 'U> =
  new:
    source: IAdaptiveList<'T> *
    [<InlineIfLambda>] build: (IReadOnlyList<'T> -> ResizeArray<'U>) ->
      PollListSourceNode<'T, 'U>

  interface IAdaptiveList<'U>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// The window <c>[offset, offset + count)</c> of a list with adaptive bounds
/// (FDA <c>AList.subA</c> parity, poll node). All three dependencies — the
/// source list and the two bound scalars — are re-read on every read
/// (dependency registration); the window and the positional diff run only
/// when any of their versions moved, so clean reads allocate nothing and run
/// no user code (library invariant 5). The <c>build</c> route of
/// <c>PollListSourceNode</c> cannot gate: its closure may read additional
/// adaptive inputs, so this node exists with the extra versions tracked
/// explicitly.
/// </summary>
type SubListNode<'T> =
  new:
    source: IAdaptiveList<'T> *
    offset: IAdaptiveValue<int> *
    count: IAdaptiveValue<int> ->
      SubListNode<'T>

  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// A stable sort node (FDA <c>AList.sortWith</c> parity, poll model). The
/// keys are computed with their input positions (the <c>sortByi</c> mapping
/// contract); the sort is stable by position. The source is re-read on every
/// read (dependency registration); keys, sort and diff run only when the
/// source's version moved, so clean reads allocate nothing and run no user
/// code (library invariant 5). The <c>keyMapping</c>/<c>comparer</c> must be
/// pure functions of the element — external adaptive reads are not tracked.
/// </summary>
type SortListNode<'T, 'K> =
  new:
    source: IAdaptiveList<'T> *
    [<InlineIfLambda>] keyMapping: (int -> 'T -> 'K) *
    [<InlineIfLambda>] comparer: ('K -> 'K -> int) ->
      SortListNode<'T, 'K>

  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// Maps every element, disposing the mapped value when the element leaves its
/// position (FDA <c>AList.mapUsei</c> parity; the index is the <c>int</c>
/// input position, the positional deviation). The output is 1:1 with the
/// input; a removed or updated element disposes its mapped value. Disposing
/// the node disposes all live mapped values and clears the output.
/// </summary>
type MapUseListNode<'T, 'W when 'W: equality and 'W :> IDisposable> =
  new:
    source: IAdaptiveList<'T> * [<InlineIfLambda>] mapping: (int -> 'T -> 'W) ->
      MapUseListNode<'T, 'W>

  interface IListDeltaSink<'T>
  interface IAdaptiveList<'W>
  interface IDisposable
  interface IListSinkRegistry

/// <summary>
/// A positional lookup over an adaptive list (the node behind
/// <c>AList.tryAt</c>/<c>AList.tryGet</c>/<c>AList.tryFirst</c>). Registers
/// nothing; the position is re-read at the next read after a write, and the
/// version advances only when the element at the watched position actually
/// changed (a shift that lands the same value bumps nothing). The value is
/// re-read from the source view (O(1)).
/// </summary>
type ListLookupNode<'T> =
  new: source: IAdaptiveList<'T> * index: int -> ListLookupNode<'T>
  interface IAdaptiveValue<'T voption>
  interface IDisposable

/// <summary>
/// A last-element lookup over an adaptive list (the node behind
/// <c>AList.tryLast</c>). Registers nothing; the last element is re-read at
/// the next read after a write, and the version advances only when the last
/// element actually changed: an append, a remove of the last element, or an
/// update of the last element. An insert or remove elsewhere shifts
/// positions but leaves the last element untouched, so it bumps nothing.
/// The value is re-read from the source view (O(1)).
/// </summary>
type ListLastNode<'T> =
  new: source: IAdaptiveList<'T> -> ListLastNode<'T>
  interface IAdaptiveValue<'T voption>
  interface IDisposable

/// <summary>
/// A count over an adaptive list, projected through <paramref name="view"/>
/// (the node behind <c>AList.count</c> with <c>id</c> and <c>AList.isEmpty</c>
/// with <c>fun c -&gt; c = 0</c>). Registers nothing: the count is re-read at
/// the next read after a write; the version advances only when the projected
/// output changed, so an update (no count change) or a count change that the
/// projection collapses (2 -&gt; 3 under isEmpty) costs this node and its
/// consumers nothing.
/// </summary>
/// <remarks>
/// The view projection runs at re-sync time: keep it cheap (the built-in
/// uses are <c>id</c> and <c>fun c -&gt; c = 0</c>).
/// </remarks>
type ListCountNode<'T, 'Out> =
  new:
    source: IAdaptiveList<'T> * [<InlineIfLambda>] view: (int -> 'Out) ->
      ListCountNode<'T, 'Out>

  interface IAdaptiveValue<'Out>
  interface IDisposable
