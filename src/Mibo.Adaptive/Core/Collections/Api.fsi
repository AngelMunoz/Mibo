namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Collections.Frozen

/// <summary>Operations on adaptive sets.</summary>
module ASet =
  /// <summary>An empty adaptive set (FDA <c>ASet.empty</c> parity).</summary>
  val empty<'T> : aset<'T>
  /// <summary>An adaptive set over fixed, immutable items.</summary>
  val inline ofSeq: items: 'T seq -> aset<'T>
  /// <summary>An adaptive set over a fixed array.</summary>
  val inline ofArray: items: 'T array -> aset<'T>
  /// <summary>An adaptive set over a fixed list.</summary>
  val inline ofList: items: 'T list -> aset<'T>
  /// <summary>An adaptive set over a fixed HashSet.</summary>
  val inline ofHashSet: items: HashSet<'T> -> aset<'T>

  /// <summary>
  /// An adaptive set whose content is fixed but computed lazily, once, at
  /// first read. Enables self-referential definitions (FDA parity: the
  /// create function runs at most once).
  /// </summary>
  val inline constant:
    [<InlineIfLambda>] create: (unit -> HashSet<'T>) -> aset<'T>

  /// <summary>Alias of <see cref="constant"/> (FDA parity: delay is constant).</summary>
  val inline delay: [<InlineIfLambda>] create: (unit -> HashSet<'T>) -> aset<'T>

  /// <summary>Maps every element of the set.</summary>
  val inline map:
    [<InlineIfLambda>] f: ('T -> 'U) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>Maps every element, keeping only the ones the mapping returns a value for.</summary>
  val inline choose:
    [<InlineIfLambda>] f: ('T -> 'U option) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>Maps every element, keeping only the ones the mapping returns a value for.</summary>
  val inline chooseV:
    [<InlineIfLambda>] f: ('T -> 'U voption) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>Keeps the elements that satisfy the predicate.</summary>
  val inline filter:
    [<InlineIfLambda>] predicate: ('T -> bool) -> set: aset<'T> -> aset<'T>
      when 'T: equality

  /// <summary>
  /// Adaptively maps every element of the set to an adaptive value (FDA
  /// <c>ASet.mapA</c> parity). The output follows the aval returned for
  /// each element; writes to the avals deliver targeted deltas.
  /// </summary>
  val inline mapA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>
  /// Adaptively maps every element of the set to an adaptive value, keeping
  /// only the elements whose aval holds <c>Some</c> (FDA
  /// <c>ASet.chooseA</c> parity).
  /// </summary>
  val inline chooseA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U option>) ->
    set: aset<'T> ->
      aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>
  /// The voption counterpart of <see cref="chooseA"/>: the mapping returns
  /// <c>aval&lt;'U voption&gt;</c> directly, without the option-to-voption
  /// wrapper node per element (the no-allocation path).
  /// </summary>
  val inline chooseAV:
    [<InlineIfLambda>] mapping: ('T -> aval<'U voption>) ->
    set: aset<'T> ->
      aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>
  /// Adaptively keeps the elements whose predicate aval holds <c>true</c>
  /// (FDA <c>ASet.filterA</c> parity).
  /// </summary>
  val inline filterA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    set: aset<'T> ->
      aset<'T>
      when 'T: equality

  /// <summary>The union of two sets.</summary>
  val inline union:
    left: aset<'T> -> right: aset<'T> -> aset<'T> when 'T: equality

  /// <summary>
  /// The union of all given sets. Deviation from FDA: FDA's
  /// <c>unionMany</c> takes an adaptive set of sets (the dynamic form lands
  /// with <c>bind</c>/<c>collect</c>, PLAN.md 7.4); this overload takes a
  /// static sequence and folds <see cref="union"/>.
  /// </summary>
  val unionMany: sets: aset<'T> seq -> aset<'T> when 'T: equality

  /// <summary>
  /// Adaptively maps over the given set and unions all resulting sets (FDA
  /// <c>ASet.collect</c> parity; PLAN.md Section 7.4). The output is the
  /// refcounted union: an element contributed by several inner sets
  /// disappears only when the last contributor drops it. This is also the
  /// dynamic <c>unionMany</c>: <c>ASet.collect id</c> over
  /// <c>IAdaptiveSet&lt;IAdaptiveSet&lt;'T&gt;&gt;</c>.
  /// </summary>
  /// <example>
  /// <code>
  /// // group numbers by parity: the output follows both the outer set and
  /// // the inner sets.
  /// let buckets = CSet.empty&lt;int&gt;
  /// let odds = CSet.empty&lt;int&gt;
  /// let evens = CSet.empty&lt;int&gt;
  /// let all = ASet.collect (fun b -&gt; if b % 2 = 0 then evens else odds) (CSet.value buckets)
  /// CSet.add 1 buckets
  /// CSet.add 2 buckets
  /// CSet.add 3 odds
  /// // all is now {3}
  /// </code>
  /// </example>
  val inline collect:
    [<InlineIfLambda>] mapping: ('T -> aset<'U>) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>
  /// Flattens the set by statically expanding each element to a sequence
  /// (FDA <c>ASet.collect'</c> parity). The expansion runs per source
  /// element change; the inner sequences are constant.
  /// </summary>
  val inline collect':
    [<InlineIfLambda>] mapping: ('T -> 'U seq) -> set: aset<'T> -> aset<'U>
      when 'T: equality and 'U: equality

  /// <summary>
  /// Maps every element, disposing the mapped value when its last source
  /// occurrence leaves (FDA <c>ASet.mapUse</c> parity). The mapped values
  /// are stable (the mapping runs once per source element). Disposing the
  /// returned disposable disposes all live mapped values and clears the
  /// output set.
  /// </summary>
  /// <example>
  /// <code>
  /// let src = CSet.ofSeq [ 1; 2 ]
  /// let cleanup, mapped = src |> ASet.mapUse (fun id -&gt; Resource(id))
  /// CSet.remove 1 src          // the resource for 1 is disposed
  /// cleanup.Dispose()          // all remaining resources are disposed
  /// </code>
  /// </example>
  val inline mapUse:
    [<InlineIfLambda>] mapping: ('A -> 'B) ->
    set: aset<'A> ->
      IDisposable * aset<'B>
      when 'A: equality and 'B: equality and 'B :> IDisposable

  /// <summary>The elements of the left set that are not in the right set.</summary>
  val inline difference:
    left: aset<'T> -> right: aset<'T> -> aset<'T> when 'T: equality

  /// <summary>The elements present in both sets.</summary>
  val inline intersect:
    left: aset<'T> -> right: aset<'T> -> aset<'T> when 'T: equality

  /// <summary>The symmetric difference: elements present in exactly one set.</summary>
  val inline xor:
    left: aset<'T> -> right: aset<'T> -> aset<'T> when 'T: equality

  /// <summary>
  /// An adaptive set over an adaptive value of a sequence. Every change of
  /// the value replaces the whole state and emits the diff as the delta
  /// (FDA <c>ASet.ofAVal</c> parity; the value carries no deltas).
  /// </summary>
  val inline ofAVal<'T, 'S when 'T: equality and 'S :> seq<'T>> :
    value: aval<'S> -> aset<'T>

  /// <summary>
  /// Adaptively maps over the given value and returns the resulting set (FDA
  /// <c>ASet.bind</c> parity; PLAN.md Section 7.4). When the value changes,
  /// the whole inner set is swapped: the old content is removed, the inner
  /// sink is unregistered eagerly, and <c>mapping</c> selects the new inner
  /// set. The inner set's own changes propagate while it is bound.
  /// </summary>
  /// <example>
  /// <code>
  /// // a set that follows the currently selected bucket
  /// let selected = CVal.create 0
  /// let buckets = [| CSet.empty&lt;int&gt;; CSet.empty&lt;int&gt; |]
  /// let visible = ASet.bind (fun i -&gt; buckets[i]) (CVal.value selected)
  /// CSet.add 7 (buckets[0])
  /// CVal.setValue 1 selected
  /// // visible is now empty (bucket 1), and bucket 0's later changes do not leak
  /// </code>
  /// </example>
  val inline bind:
    [<InlineIfLambda>] mapping: ('T -> aset<'U>) -> value: aval<'T> -> aset<'U>
      when 'U: equality

  /// <summary>
  /// An adaptive numeric range (FDA <c>ASet.range</c> parity). The set is
  /// rebuilt when either bound changes; the bounds are inclusive.
  /// </summary>
  val inline range< ^T
    when ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member One: ^T)
    and ^T: comparison> : min: aval< ^T > -> max: aval< ^T > -> aset< ^T >

  /// <summary>
  /// Adaptively maps over the two values and returns the resulting set (FDA
  /// <c>ASet.bind2</c> parity). When either value changes, the whole inner
  /// set is swapped (the bind semantics). Composed as one bind over the
  /// mapped pair (the FDA approach: nested binds would miss the inner
  /// bind's swap, which signals by version only, not by delta).
  /// </summary>
  val inline bind2:
    [<InlineIfLambda>] mapping: ('A -> 'B -> aset<'C>) ->
    a: aval<'A> ->
    b: aval<'B> ->
      aset<'C>
      when 'C: equality

  /// <summary>
  /// Adaptively maps over the three values and returns the resulting set
  /// (FDA <c>ASet.bind3</c> parity). When any value changes, the whole
  /// inner set is swapped (the bind semantics).
  /// </summary>
  val inline bind3:
    [<InlineIfLambda>] mapping: ('A -> 'B -> 'C -> aset<'D>) ->
    a: aval<'A> ->
    b: aval<'B> ->
    c: aval<'C> ->
      aset<'D>
      when 'D: equality

  /// <summary>
  /// An adaptive set over an external reader function. The reader is called
  /// on every read (poll); the node diffs the result against its state and
  /// emits the diff as the delta. Pull-based: nothing tells this node when
  /// the underlying data changes, so consumers must re-read it (FDA
  /// <c>ASet.ofReader</c> is pull-based too).
  /// </summary>
  val inline ofReader:
    [<InlineIfLambda>] reader: (unit -> HashSet<'T>) -> aset<'T>
      when 'T: equality

  /// <summary>
  /// An adaptive set driven by a compute function (FDA <c>ASet.custom</c>
  /// parity, pull model). The compute receives the current view and a delta
  /// builder; it appends the operations that describe the change since the
  /// previous call (for example, consuming its own event queue).
  /// </summary>
  val inline custom:
    [<InlineIfLambda>] compute:
      (IReadOnlySet<'T> -> SetDeltaBuilder<'T> -> unit) ->
      aset<'T>
      when 'T: equality

  /// <summary>
  /// Creates an adaptive set from an external snapshot function and an
  /// invalidate handle (FDA <c>ASet.ofExternal</c> parity, MAPA-DESIGN §1.1).
  /// The snapshot runs at most once per invalidate, on the next read, and is
  /// diffed against the previous snapshot; not invalidated → reads are
  /// O(1) and allocate nothing. The handle is O(1) to call and thread-safe
  /// (a foreign-thread call is posted to the owner context and applied at
  /// the next graph operation).
  /// </summary>
  /// <example>
  /// <code>
  /// let mutable current = HashSet [ 1; 2; 3 ]
  /// let set, invalidate = ASet.ofExternal (fun () -&gt; current :&gt; IReadOnlySet&lt;_&gt;)
  /// current &lt;- HashSet [ 1; 3 ]
  /// invalidate ()
  /// let forced = ASet.force set   // { 1; 3 }
  /// </code>
  /// </example>
  val inline ofExternal:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlySet<'T>) ->
      aset<'T> * (unit -> unit)
      when 'T: equality

  /// <summary>
  /// Adaptively reduces the set with the given <see cref="AdaptiveReduction"/>.
  /// The state is updated incrementally from deltas: added elements apply
  /// <c>add</c>; removed elements apply <c>sub</c> (or recompute the whole
  /// state when <c>sub</c> returns <c>ValueNone</c>).
  /// </summary>
  val inline reduce:
    reduction: AdaptiveReduction<'a, 's, 'v> -> set: aset<'a> -> aval<'v>
      when 'a: equality

  /// <summary>
  /// Maps every element, then reduces the mapped values with the given
  /// <see cref="AdaptiveReduction"/>. The mapping runs per delta element.
  /// </summary>
  val inline reduceBy:
    reduction: AdaptiveReduction<'b, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('a -> 'b) ->
    set: aset<'a> ->
      aval<'v>
      when 'a: equality

  /// <summary>
  /// Adaptively folds the set with <c>add</c>; every removal recomputes the
  /// whole fold (the fold operation is not invertible in general). Use
  /// <see cref="foldGroup"/> when the operation has an inverse.
  /// </summary>
  val inline fold:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    zero: 's ->
    set: aset<'a> ->
      aval<'s>
      when 'a: equality

  /// <summary>
  /// Adaptively folds the set with an invertible <c>subtract</c>: removals
  /// update the state without a recompute.
  /// </summary>
  val inline foldGroup:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    [<InlineIfLambda>] subtract: ('s -> 'a -> 's) ->
    zero: 's ->
    set: aset<'a> ->
      aval<'s>
      when 'a: equality

  /// <summary>
  /// Adaptively folds the set; a removal applies <c>trySubtract</c> when it
  /// returns a value, otherwise the whole fold recomputes.
  /// </summary>
  val inline foldHalfGroup:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    [<InlineIfLambda>] trySubtract: ('s -> 'a -> 's voption) ->
    zero: 's ->
    set: aset<'a> ->
      aval<'s>
      when 'a: equality

  /// <summary>
  /// Adaptively gets the number of elements. Incremental: maintained per
  /// delta, no full rescan.
  /// </summary>
  val inline count: set: aset<'T> -> aval<int> when 'T: equality
  /// <summary>
  /// Adaptively tests if the set is empty. Incremental: only a change that
  /// crosses the empty/non-empty boundary re-evaluates this value or its
  /// dependents.
  /// </summary>
  val inline isEmpty: set: aset<'T> -> aval<bool> when 'T: equality

  /// <summary>
  /// Adaptively tests if the set contains the given element. Per-element
  /// precise (O(1) on read) for a direct changeable source: a write to an
  /// unrelated element does not re-evaluate this value or its dependents.
  /// On a derived source the branch re-evaluates at most once per upstream
  /// change (pull-lazy: the per-element gate runs at the next read's
  /// drain).
  /// </summary>
  val inline contains:
    value: 'T -> set: aset<'T> -> aval<bool> when 'T: equality

  /// <summary>Adaptively tests if any element satisfies the predicate.</summary>
  val inline exists:
    [<InlineIfLambda>] predicate: ('T -> bool) -> set: aset<'T> -> aval<bool>
      when 'T: equality

  /// <summary>Adaptively tests if every element satisfies the predicate.</summary>
  val inline forall:
    [<InlineIfLambda>] predicate: ('T -> bool) -> set: aset<'T> -> aval<bool>
      when 'T: equality

  /// <summary>Adaptively counts the elements that satisfy the predicate.</summary>
  val inline countBy:
    [<InlineIfLambda>] predicate: ('T -> bool) -> set: aset<'T> -> aval<int>
      when 'T: equality

  /// <summary>
  /// Adaptively reduces the set after mapping every element to an adaptive
  /// value (FDA <c>ASet.reduceByA</c> parity). The mapped values must be
  /// equality-comparable (the mapA node's constraint). Composition: the
  /// mapping produces distinct pairs <c>struct (x, v)</c>, so duplicate
  /// mapped values keep their multiplicity (a plain mapA would deduplicate
  /// them); the reduction projects the value side.
  /// </summary>
  val inline reduceByA:
    reduction: AdaptiveReduction<'U, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    set: aset<'T> ->
      aval<'v>
      when 'U: equality and 'T: equality

  /// <summary>
  /// Adaptively counts the elements whose predicate aval holds <c>true</c>
  /// (FDA <c>ASet.countByA</c> parity). Composition: filterA + count
  /// (element-preserving, unlike a bool-mapped reduce).
  /// </summary>
  val inline countByA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    set: aset<'T> ->
      aval<int>
      when 'T: equality

  /// <summary>Adaptively tests if any element's predicate aval holds <c>true</c> (FDA <c>ASet.existsA</c> parity).</summary>
  val inline existsA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    set: aset<'T> ->
      aval<bool>
      when 'T: equality

  /// <summary>Adaptively tests if every element's predicate aval holds <c>true</c> (FDA <c>ASet.forallA</c> parity).</summary>
  val inline forallA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    set: aset<'T> ->
      aval<bool>
      when 'T: equality

  /// <summary>Adaptively sums the avals mapped from the elements (FDA <c>ASet.sumByA</c> parity).</summary>
  val inline sumByA<'T, ^U
    when 'T: equality
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)
    and ^U: equality> :
    [<InlineIfLambda>] mapping: ('T -> aval< ^U >) ->
    set: aset<'T> ->
      aval< ^U >
      when 'T: equality

  /// <summary>
  /// Adaptively averages the avals mapped from the elements (FDA
  /// <c>ASet.averageByA</c> parity; needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>).
  /// </summary>
  val inline averageByA<'T, ^U
    when 'T: equality
    and ^U: (static member DivideByInt: ^U * int -> ^U)
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)
    and ^U: equality> :
    [<InlineIfLambda>] mapping: ('T -> aval< ^U >) ->
    set: aset<'T> ->
      aval< ^U >
      when 'T: equality

  /// <summary>Adaptively sums the elements.</summary>
  val inline sum< ^T
    when ^T: (static member Zero: ^T)
    and ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member (-): ^T * ^T -> ^T)
    and ^T: equality> : set: aset< ^T > -> aval< ^T >

  /// <summary>Adaptively sums the mapped elements.</summary>
  val inline sumBy<'T, ^U
    when 'T: equality
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('T -> ^U) -> set: aset<'T> -> aval< ^U >
      when 'T: equality

  /// <summary>
  /// Adaptively averages the elements (needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>). The average is sum/count.
  /// </summary>
  val inline average< ^T
    when ^T: (static member DivideByInt: ^T * int -> ^T)
    and ^T: (static member Zero: ^T)
    and ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member (-): ^T * ^T -> ^T)
    and ^T: equality> : set: aset< ^T > -> aval< ^T >

  /// <summary>
  /// Adaptively averages the mapped elements (needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>).
  /// </summary>
  val inline averageBy<'T, ^U
    when 'T: equality
    and ^U: (static member DivideByInt: ^U * int -> ^U)
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)
    and ^U: equality> :
    [<InlineIfLambda>] mapping: ('T -> ^U) -> set: aset<'T> -> aval< ^U >
      when 'T: equality

  /// <summary>Adaptively gets the minimum element, or <c>ValueNone</c> when empty.</summary>
  val inline tryMin: set: aset<'T> -> aval<'T voption> when 'T: comparison
  /// <summary>Adaptively gets the maximum element, or <c>ValueNone</c> when empty.</summary>
  val inline tryMax: set: aset<'T> -> aval<'T voption> when 'T: comparison

  /// <summary>
  /// Adaptively gets the minimum of the avals mapped from the elements, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family, mirroring <see cref="tryMin"/>).
  /// </summary>
  val inline tryMinA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    set: aset<'T> ->
      aval<'U voption>
      when 'T: equality and 'U: comparison

  /// <summary>
  /// Adaptively gets the maximum of the avals mapped from the elements, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family, mirroring <see cref="tryMax"/>).
  /// </summary>
  val inline tryMaxA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    set: aset<'T> ->
      aval<'U voption>
      when 'T: equality and 'U: comparison

  /// <summary>A constant set with a single element.</summary>
  val inline single: value: 'T -> aset<'T>
  /// <summary>
  /// Materializes the set as an adaptive value. Every change materializes a
  /// new immutable <see cref="FrozenSet&lt;'T&gt;"/> (the retain boundary,
  /// like <see cref="force"/>); the value is safe to retain.
  /// </summary>
  val inline toAVal: set: aset<'T> -> aval<FrozenSet<'T>>
  /// <summary>
  /// Returns a transient view of the current state. Valid only until the next
  /// write on the owner thread; do not retain or mutate it. Use
  /// <see cref="force"/> to materialize a snapshot that is safe to retain.
  /// </summary>
  val inline getValue: set: aset<'T> -> IReadOnlySet<'T>
  /// <summary>
  /// Materializes the current state as an immutable <see cref="FrozenSet&lt;'T&gt;"/>.
  /// This is the only collection operation that allocates; the result is safe to
  /// retain and the library never touches it again. Runs the pending delta
  /// processing (drain) first.
  /// </summary>
  val inline force: set: aset<'T> -> FrozenSet<'T>

  /// <summary>
  /// The sorted set as a list, using the given comparison (gap sheet §10.2,
  /// stable, poll node; a sorted set is a list by construction).
  /// </summary>
  val inline sortWith:
    [<InlineIfLambda>] comparer: ('T -> 'T -> int) -> set: aset<'T> -> alist<'T>
      when 'T: equality

  /// <summary>The sorted set as a list, ascending (gap sheet §10.2, stable).</summary>
  val inline sort: set: aset<'T> -> alist<'T> when 'T: comparison
  /// <summary>The sorted set as a list, descending (gap sheet §10.2, stable).</summary>
  val inline sortDescending: set: aset<'T> -> alist<'T> when 'T: comparison

  /// <summary>
  /// The set sorted by the keys given by the projection, as a list (gap
  /// sheet §10.2, stable).
  /// </summary>
  val inline sortBy:
    [<InlineIfLambda>] f: ('T -> 'K) -> set: aset<'T> -> alist<'T>
      when 'T: equality and 'K: comparison

  /// <summary>The set sorted by the keys given by the projection, descending (gap sheet §10.2, stable).</summary>
  val inline sortByDescending:
    [<InlineIfLambda>] f: ('T -> 'K) -> set: aset<'T> -> alist<'T>
      when 'T: equality and 'K: comparison

  /// <summary>Materializes the F# <c>Set</c> counterpart (sorted, structural equality).</summary>
  val inline toSet: set: aset<'T> -> Set<'T> when 'T: comparison

/// <summary>Operations on changeable sets.</summary>
module CSet =
  /// <summary>An empty changeable set.</summary>
  val inline empty<'T> : cset<'T>
  /// <summary>A changeable set with the given items.</summary>
  val inline ofSeq: items: 'T seq -> cset<'T>
  /// <summary>Adds an element. No-op when already present.</summary>
  val inline add: item: 'T -> set: cset<'T> -> unit
  /// <summary>Removes an element. No-op when absent.</summary>
  val inline remove: item: 'T -> set: cset<'T> -> unit
  /// <summary>
  /// Posts an add (the <c>cval.Post</c> handoff pattern): queues the
  /// operation and returns immediately. Safe from any thread. The owner
  /// thread applies the queued operations at the next graph operation
  /// (reads and writes auto-drain) or at <c>Posting.pump</c>, as one batch:
  /// one net delta, one notification delivery. A burst is coalesced into a
  /// single handoff.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CSet.postAdd item items
  /// // owner thread: the next read applies the post automatically
  /// let view = ASet.force items
  /// </code>
  /// </example>
  val inline postAdd: item: 'T -> set: cset<'T> -> unit
  /// <summary>Posts a remove. Safe from any thread. See <see cref="postAdd"/> for the application contract.</summary>
  val inline postRemove: item: 'T -> set: cset<'T> -> unit

  /// <summary>
  /// Posts a full replace. Safe from any thread. See <see cref="postAdd"/>
  /// for the application contract; a posted replace supersedes the other
  /// ops of the same pending batch (the transaction semantics of
  /// <see cref="set"/>).
  /// </summary>
  val inline postSet:
    value: Set<'T> -> set: cset<'T> -> unit when 'T: comparison

  /// <summary>Replaces the whole set.</summary>
  val inline set: value: Set<'T> -> set: cset<'T> -> unit when 'T: comparison
  /// <summary>
  /// Replaces the whole set and returns whether the content changed (FDA
  /// <c>cset.UpdateTo</c> parity). Inside an active transaction with pending
  /// writes, compares against the pending set instead of the committed set.
  /// An equal target marks nothing.
  /// </summary>
  val inline updateTo: target: 'T seq -> set: cset<'T> -> bool
  /// <summary>
  /// Applies a batch of set operations (FDA <c>cset.Perform</c> parity). The
  /// batch is applied atomically: sinks receive one net delta. Adding and
  /// removing the same element within the batch cancels.
  /// </summary>
  val perform: delta: SetDeltaBuilder<'T> -> set: cset<'T> -> unit
  /// <summary>Adds all the given elements (FDA <c>cset.UnionWith</c> parity; one atomic batch).</summary>
  val inline unionWith: other: 'T seq -> set: cset<'T> -> unit
  /// <summary>Removes all the given elements (FDA <c>cset.ExceptWith</c> parity; one atomic batch).</summary>
  val inline exceptWith: other: 'T seq -> set: cset<'T> -> unit
  /// <summary>Keeps only the elements also present in <c>other</c> (FDA <c>cset.IntersectWith</c> parity; one atomic batch).</summary>
  val inline intersectWith: other: 'T seq -> set: cset<'T> -> unit
  /// <summary>Views the changeable set as an adaptive set.</summary>
  val inline value: set: cset<'T> -> aset<'T>
  /// <summary>Materializes the current state as an immutable snapshot.</summary>
  val inline force: set: cset<'T> -> FrozenSet<'T>
  /// <summary>Materializes the F# <c>Set</c> counterpart.</summary>
  val inline toSet: set: cset<'T> -> Set<'T> when 'T: comparison

/// <summary>Operations on adaptive maps.</summary>
module AMap =
  /// <summary>An empty adaptive map (FDA <c>AMap.empty</c> parity).</summary>
  val empty<'K, 'V when 'K: equality> : amap<'K, 'V> when 'K: equality

  /// <summary>
  /// An adaptive map whose content is fixed but computed lazily, once, at
  /// first read. Enables self-referential definitions (FDA parity: the
  /// create function runs at most once; deviation: FDA's create returns a
  /// <c>HashMap</c>, ours returns a <c>Dictionary</c>).
  /// </summary>
  val inline constant:
    [<InlineIfLambda>] create: (unit -> Dictionary<'K, 'V>) -> amap<'K, 'V>
      when 'K: equality

  /// <summary>Alias of <see cref="constant"/> (symmetry with <c>ASet.delay</c>; FDA has no <c>AMap.delay</c>).</summary>
  val inline delay:
    [<InlineIfLambda>] create: (unit -> Dictionary<'K, 'V>) -> amap<'K, 'V>
      when 'K: equality

  /// <summary>An adaptive map over fixed, immutable entries.</summary>
  val inline ofSeq: items: ('K * 'V) seq -> amap<'K, 'V> when 'K: equality
  /// <summary>An adaptive map over a fixed array of entries.</summary>
  val inline ofArray: items: ('K * 'V) array -> amap<'K, 'V> when 'K: equality
  /// <summary>An adaptive map over a fixed list of entries.</summary>
  val inline ofList: items: ('K * 'V) list -> amap<'K, 'V> when 'K: equality
  /// <summary>An adaptive map over a fixed F# <c>Map</c>.</summary>
  val inline ofMap: items: Map<'K, 'V> -> amap<'K, 'V> when 'K: comparison

  /// <summary>Maps every entry of the map.</summary>
  val inline map:
    [<InlineIfLambda>] f: ('K -> 'V -> 'U) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>Maps every entry, keeping only the ones the mapping returns a value for.</summary>
  val inline choose:
    [<InlineIfLambda>] f: ('K -> 'V -> 'U option) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>Maps every entry, keeping only the ones the mapping returns a value for.</summary>
  val inline chooseV:
    [<InlineIfLambda>] f: ('K -> 'V -> 'U voption) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>Maps the values only (FDA <c>AMap.map'</c> parity; the V suffix is the value-only convention).</summary>
  val inline mapV:
    [<InlineIfLambda>] f: ('V -> 'U) -> mapValue: amap<'K, 'V> -> amap<'K, 'U>
      when 'K: equality

  /// <summary>Unions both maps, resolving colliding keys with the given function.</summary>
  val inline unionWith:
    [<InlineIfLambda>] resolve: ('K -> 'V -> 'V -> 'V) ->
    left: amap<'K, 'V> ->
    right: amap<'K, 'V> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Unions both maps, preferring the RIGHT value when keys collide
  /// (FDA parity: <c>union a b = unionWith (fun _ _ r -> r) a b</c>).
  /// </summary>
  val inline union:
    left: amap<'K, 'V> -> right: amap<'K, 'V> -> amap<'K, 'V> when 'K: equality

  /// <summary>
  /// The keys present in both maps, with the values paired. Struct pair:
  /// the voption-first convention collapses FDA's <c>intersect</c> (tuple)
  /// and <c>intersectV</c> (struct) into the struct form.
  /// </summary>
  val inline intersect:
    left: amap<'K, 'V1> -> right: amap<'K, 'V2> -> amap<'K, struct ('V1 * 'V2)>
      when 'K: equality

  /// <summary>
  /// Alias of <see cref="intersect"/> (FDA parity name; our intersect is
  /// already the struct-pair form, gap sheet §4.6).
  /// </summary>
  val inline intersectV:
    left: amap<'K, 'V1> -> right: amap<'K, 'V2> -> amap<'K, struct ('V1 * 'V2)>
      when 'K: equality

  /// <summary>Intersects both maps, combining the paired values.</summary>
  val inline intersectWith:
    [<InlineIfLambda>] combine: ('K -> 'V1 -> 'V2 -> 'V3) ->
    left: amap<'K, 'V1> ->
    right: amap<'K, 'V2> ->
      amap<'K, 'V3>
      when 'K: equality

  /// <summary>
  /// The keys present in the left map but not in the right map, with the
  /// left values (the AMap counterpart of <c>ASet.difference</c>). Right
  /// values are ignored; only the right keys matter.
  /// </summary>
  val inline difference:
    left: amap<'K, 'V> -> right: amap<'K, 'V> -> amap<'K, 'V> when 'K: equality

  /// <summary>
  /// Groups the entries of a map by a computed key (FDA <c>AMap.groupBy</c>
  /// parity). The output entries are live adaptive maps: the per-group
  /// content follows the source adaptively, and the groups' own changes
  /// reach the consumers without re-reading the whole map. A group
  /// disappears when it becomes empty (removed at the next drain); a key
  /// whose value changes group is moved between groups.
  /// </summary>
  /// <example>
  /// <code>
  /// // documents grouped by author; the per-author map stays live
  /// let byAuthor = AMap.groupBy (fun _ doc -> doc.Author) documents
  /// // adaptively count each author
  /// let counts =
  ///     byAuthor
  ///     |> AMap.mapA (fun _ group -> AMap.count group)
  /// </code>
  /// </example>
  val inline groupBy:
    [<InlineIfLambda>] keyOf: ('K -> 'V -> 'G) ->
    mapValue: amap<'K, 'V> ->
      amap<'G, amap<'K, 'V>>
      when 'K: equality and 'G: equality

  /// <summary>
  /// Merges both maps with a mapping that receives the key and both side
  /// values (voptions) and returns the output value (voption). The mapping
  /// is called only when at least one side has a value (FDA parity); a key
  /// with no value on either side is removed without a call. Voption-first:
  /// this is FDA's <c>choose2V</c> (the option variant is not provided).
  /// </summary>
  val inline choose2:
    [<InlineIfLambda>] mapping: ('K -> 'V1 option -> 'V2 option -> 'V3 option) ->
    left: amap<'K, 'V1> ->
    right: amap<'K, 'V2> ->
      amap<'K, 'V3>
      when 'K: equality

  /// <summary>
  /// Merges both maps with a mapping that receives the key and both side
  /// values (voptions) and returns the output value (voption). The mapping
  /// is called only when at least one side has a value (FDA parity); a key
  /// with no value on either side is removed without a call. Voption-first:
  /// this is FDA's <c>choose2V</c> (the option variant is not provided).
  /// </summary>
  val inline choose2V:
    [<InlineIfLambda>] mapping:
      ('K -> 'V1 voption -> 'V2 voption -> 'V3 voption) ->
    left: amap<'K, 'V1> ->
    right: amap<'K, 'V2> ->
      amap<'K, 'V3>
      when 'K: equality

  /// <summary>
  /// A map from a set of entries, keeping ALL values of a key in a HashSet
  /// (FDA <c>ofASet</c> parity). A changed value set emits a fresh HashSet
  /// in the delta (this node allocates by design).
  /// </summary>
  val inline ofASet:
    elements: aset<'K * 'V> -> amap<'K, HashSet<'V>>
      when 'K: equality and 'V: equality

  /// <summary>
  /// A map from a set of entries; duplicate keys keep the LAST value
  /// (FDA <c>ofASetIgnoreDuplicates</c> parity: the constant path keeps the
  /// last value, the delta path is arbitrary).
  /// </summary>
  val inline ofASetIgnoreDuplicates:
    elements: aset<'K * 'V> -> amap<'K, 'V> when 'K: equality and 'V: equality

  /// <summary>
  /// A map from a set, deriving the key from every value and keeping ALL
  /// values of a key in a HashSet (FDA <c>ofASetMapped</c> parity).
  /// </summary>
  val inline ofASetMapped:
    [<InlineIfLambda>] getKey: ('V -> 'K) ->
    elements: aset<'V> ->
      amap<'K, HashSet<'V>>
      when 'V: equality and 'K: equality

  /// <summary>
  /// A map from a set, deriving the key from every value; duplicate keys
  /// keep the LAST value.
  /// </summary>
  val inline ofASetMappedIgnoreDuplicates:
    [<InlineIfLambda>] getKey: ('V -> 'K) -> elements: aset<'V> -> amap<'K, 'V>
      when 'V: equality and 'K: equality

  /// <summary>Maps the keys of a set to entries (FDA <c>mapSet</c> parity: the mapping runs per key).</summary>
  val inline mapSet:
    [<InlineIfLambda>] mapping: ('K -> 'V) -> set: aset<'K> -> amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// An adaptive set of the map's key/value pairs (FDA <c>AMap.toASet</c>
  /// parity, gap sheet §4.14). Struct pairs: the library convention (cf.
  /// <see cref="intersect"/>). The former keys behavior moved to
  /// <see cref="keys"/>.
  /// </summary>
  val inline toASet:
    mapValue: amap<'K, 'V> -> aset<struct ('K * 'V)>
      when 'K: equality and 'V: equality

  /// <summary>An adaptive set of the map's keys (gap sheet §4.14).</summary>
  val inline keys: mapValue: amap<'K, 'V> -> aset<'K> when 'K: equality
  /// <summary>
  /// An adaptive list of the map's entries (FDA <c>AMap.toAList</c> parity,
  /// poll node). The order is the map's iteration order, stable while the
  /// map does not change.
  /// </summary>
  val inline toAList: mapValue: amap<'K, 'V> -> alist<'K * 'V> when 'K: equality
  /// <summary>
  /// An adaptive map of a list of entries (FDA <c>AMap.ofAList</c> parity).
  /// Duplicate keys: the last entry wins.
  /// </summary>
  val inline ofAList: list: alist<'K * 'V> -> amap<'K, 'V> when 'K: equality

  /// <summary>An adaptive set of the map's distinct values (FDA <c>toASetValues</c> parity).</summary>
  val inline toASetValues:
    mapValue: amap<'K, 'V> -> aset<'V> when 'K: equality and 'V: equality

  /// <summary>
  /// An adaptive map over an adaptive value of a sequence of entries. Every
  /// change of the value replaces the whole state and emits the diff as the
  /// delta (FDA <c>AMap.ofAVal</c> parity; the value carries no deltas).
  /// </summary>
  val inline ofAVal<'K, 'V, 'S when 'K: equality and 'S :> seq<'K * 'V>> :
    value: aval<'S> -> amap<'K, 'V>

  /// <summary>
  /// Adaptively maps over the given value and returns the resulting map (FDA
  /// <c>AMap.bind</c> parity; PLAN.md Section 7.4). When the value changes,
  /// the whole inner map is swapped: the old content is removed, the inner
  /// sink is unregistered eagerly, and <c>mapping</c> selects the new inner
  /// map. The inner map's own changes propagate while it is bound.
  /// </summary>
  /// <example>
  /// <code>
  /// // a map that follows the currently selected table
  /// let selected = CVal.create 0
  /// let tables = [| CMap.empty&lt;string, int&gt;; CMap.empty&lt;string, int&gt; |]
  /// let visible = AMap.bind (fun i -&gt; tables[i]) (CVal.value selected)
  /// CMap.addOrUpdate "health" 10 (tables[0])
  /// CVal.setValue 1 selected
  /// // visible is now empty, and table 0's later changes do not leak
  /// </code>
  /// </example>
  val inline bind:
    [<InlineIfLambda>] mapping: ('T -> amap<'K, 'V>) ->
    value: aval<'T> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Adaptively maps over the two values and returns the resulting map (FDA
  /// <c>AMap.bind2</c> parity). When either value changes, the whole inner
  /// map is swapped (the bind semantics). Composed as one bind over the
  /// mapped pair (the FDA approach: nested binds would miss the inner
  /// bind's swap, which signals by version only, not by delta).
  /// </summary>
  val inline bind2:
    [<InlineIfLambda>] mapping: ('A -> 'B -> amap<'K, 'V>) ->
    a: aval<'A> ->
    b: aval<'B> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Adaptively maps over the three values and returns the resulting map
  /// (FDA <c>AMap.bind3</c> parity). When any value changes, the whole
  /// inner map is swapped (the bind semantics).
  /// </summary>
  val inline bind3:
    [<InlineIfLambda>] mapping: ('A -> 'B -> 'C -> amap<'K, 'V>) ->
    a: aval<'A> ->
    b: aval<'B> ->
    c: aval<'C> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// An adaptive map driven by a compute function (FDA <c>AMap.custom</c>
  /// parity, pull model). The compute receives the current view and a delta
  /// builder; it appends the operations that describe the change since the
  /// previous call (for example, consuming its own event queue).
  /// </summary>
  val inline custom:
    [<InlineIfLambda>] compute:
      (IReadOnlyDictionary<'K, 'V> -> MapDeltaBuilder<'K, 'V> -> unit) ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Creates an adaptive map from an external snapshot function and an
  /// invalidate handle (FDA <c>AMap.ofExternal</c> parity, MAPA-DESIGN §1.1).
  /// The snapshot runs at most once per invalidate, on the next read, and is
  /// diffed against the previous snapshot (equal values elided); not
  /// invalidated → reads are O(1) and allocate nothing. The handle is O(1)
  /// to call and thread-safe (a foreign-thread call is posted to the owner
  /// context and applied at the next graph operation).
  /// </summary>
  /// <example>
  /// <code>
  /// let mutable current = dict [ 1, "a" ]
  /// let map, invalidate = AMap.ofExternal (fun () -&gt; current :&gt; IReadOnlyDictionary&lt;_, _&gt;)
  /// current &lt;- dict [ 1, "a"; 2, "b" ]
  /// invalidate ()
  /// let forced = AMap.force map   // [ 1, "a"; 2, "b" ]
  /// </code>
  /// </example>
  val inline ofExternal:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlyDictionary<'K, 'V>) ->
      amap<'K, 'V> * (unit -> unit)
      when 'K: equality

  /// <summary>
  /// Maps every entry, disposing the mapped value when its key leaves (FDA
  /// <c>AMap.mapUse</c> parity). The mapped values are stable (the mapping
  /// runs once per key). Disposing the returned disposable disposes all
  /// live mapped values and clears the output map.
  /// </summary>
  /// <example>
  /// <code>
  /// let src = CMap.ofSeq [ 1, "a"; 2, "b" ]
  /// let cleanup, mapped = src |> AMap.mapUse (fun id _ -&gt; Resource(id))
  /// CMap.remove 1 src              // the resource for key 1 is disposed
  /// cleanup.Dispose()              // all remaining resources are disposed
  /// </code>
  /// </example>
  val inline mapUse:
    [<InlineIfLambda>] mapping: ('K -> 'V -> 'W) ->
    mapValue: amap<'K, 'V> ->
      IDisposable * amap<'K, 'W>
      when 'K: equality and 'W: equality and 'W :> IDisposable

  /// <summary>Keeps the entries that satisfy the predicate.</summary>
  val inline filter:
    [<InlineIfLambda>] predicate: ('K -> 'V -> bool) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>Keeps the entries whose value satisfies the predicate (FDA <c>AMap.filter'</c> parity; the V suffix is the value-only convention).</summary>
  val inline filterV:
    [<InlineIfLambda>] predicate: ('V -> bool) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Adaptively maps every entry of the map to an adaptive value (FDA
  /// <c>AMap.mapA</c> parity). The output follows the aval returned for
  /// each entry; writes to the avals deliver targeted deltas.
  /// </summary>
  val inline mapA:
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U>) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>
  /// Adaptively maps every entry of the map to an adaptive value, keeping
  /// only the entries whose aval holds <c>Some</c> (FDA
  /// <c>AMap.chooseA</c> parity).
  /// </summary>
  val inline chooseA:
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U option>) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>
  /// The voption counterpart of <see cref="chooseA"/>: the mapping returns
  /// <c>aval&lt;'U voption&gt;</c> directly, without the option-to-voption
  /// wrapper node per entry (the no-allocation path).
  /// </summary>
  val inline chooseAV:
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U voption>) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'U>
      when 'K: equality

  /// <summary>
  /// Adaptively keeps the entries whose predicate aval holds <c>true</c>
  /// (FDA <c>AMap.filterA</c> parity).
  /// </summary>
  val inline filterA:
    [<InlineIfLambda>] predicate: ('K -> 'V -> aval<bool>) ->
    mapValue: amap<'K, 'V> ->
      amap<'K, 'V>
      when 'K: equality

  /// <summary>
  /// Equi-joins two maps on a computed key (the map analog of
  /// <c>AVal.map2</c>). The left map is enumerated per key; the join key is
  /// computed from the left entry; the right map is looked up per entry
  /// (never enumerated or rebuilt). The mapping receives the left key, the
  /// left value as an adaptive value, and the right-side value (or
  /// <c>ValueNone</c> when the join key is absent), and returns the output
  /// aval; a <c>ValueNone</c> output drops the entry (choose semantics).
  /// Output entries are keyed by the left key.
  /// </summary>
  /// <remarks>
  /// The per-key subgraph is built once and updated in place: a left update
  /// re-applies a swappable value cell (no rebuild, no per-frame
  /// allocation), and a join-key change (rare) re-runs the mapping against
  /// the new lookup. Right-map changes reach the entries through the lookup
  /// (read-time gate) on the next read. A left-join is the <c>ValueNone</c>
  /// case of the mapping; an inner join drops the entry when the right side
  /// is <c>ValueNone</c>.
  /// </remarks>
  /// <remarks>
  /// Argument order: the two maps come first, so the lambdas elaborate
  /// after the map types are pinned — a record-field access in
  /// <c>keyOfLeft</c> or the mapping resolves against the actual map types,
  /// not the first record in scope with a matching field. The pipe form
  /// does not apply: a piped value lands in the mapping slot, a compile
  /// error.
  /// </remarks>
  /// <remarks>
  /// Performance guidance for hot per-key subgraphs (docs/2026-08-10-JOIN-
  /// DESIGN.md §6): the per-key subgraph is forced per updated key per read.
  /// A coarser join key reduces the entry count, the direct lever. A static-
  /// input subgraph with same-typed inputs is cheaper on a fixed-dependency
  /// node (<c>AVal.mapN</c>/<c>AVal.reduce</c>) than on the general node
  /// (~40% measured on the recompute); heterogeneous inputs (this mapping's
  /// cell + lookup) have no fixed-dependency combinator yet. Batching the
  /// left-map writes of one frame in <c>Transaction.run</c> cuts the
  /// write-side cost; a clean read (no write since the last read) costs
  /// nothing.
  /// </remarks>
  /// <example>
  /// <code>
  /// // orders join their product's current price; a product removed from
  /// // the catalog falls back to the price stored on the order
  /// let orderViews =
  ///     AMap.joinOn
  ///         orders
  ///         products
  ///         (fun _ order -> order.ProductId)
  ///         (fun _ orderV priceV ->
  ///             AVal.map2
  ///                 (fun order price ->
  ///                     ValueSome
  ///                         { Order = order
  ///                           Price = price |> ValueOption.defaultValue order.StoredPrice })
  ///                 orderV
  ///                 priceV)
  /// </code>
  /// </example>
  val inline joinOn:
    left: amap<'K1, 'V1> ->
    right: amap<'K2, 'V2> ->
    [<InlineIfLambda>] keyOfLeft: ('K1 -> 'V1 -> 'K2) ->
    [<InlineIfLambda>] mapping:
      ('K1 -> aval<'V1> -> aval<'V2 voption> -> aval<'U voption>) ->
      amap<'K1, 'U>
      when 'K1: equality and 'K2: equality

  /// <summary>
  /// Adaptively reduces the map with the given <see cref="AdaptiveReduction"/>
  /// over the values. The state is updated incrementally from deltas: a Set
  /// on an existing key subtracts the old value, then adds the new one.
  /// </summary>
  val inline reduce:
    reduction: AdaptiveReduction<'a, 's, 'v> ->
    mapValue: amap<'k, 'a> ->
      aval<'v>
      when 'k: equality

  /// <summary>
  /// Maps every entry, then reduces the mapped values with the given
  /// <see cref="AdaptiveReduction"/>. The mapping runs per delta entry.
  /// </summary>
  val inline reduceBy:
    reduction: AdaptiveReduction<'b, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('k -> 'a -> 'b) ->
    mapValue: amap<'k, 'a> ->
      aval<'v>
      when 'k: equality

  /// <summary>
  /// Adaptively folds the map with <c>add</c>; every removal recomputes the
  /// whole fold. Use <see cref="foldGroup"/> when the operation has an inverse.
  /// </summary>
  val inline fold:
    [<InlineIfLambda>] add: ('s -> 'k -> 'v -> 's) ->
    zero: 's ->
    mapValue: amap<'k, 'v> ->
      aval<'s>
      when 'k: equality

  /// <summary>
  /// Adaptively folds the map with an invertible <c>subtract</c>: removals
  /// update the state without a recompute.
  /// </summary>
  val inline foldGroup:
    [<InlineIfLambda>] add: ('s -> 'k -> 'v -> 's) ->
    [<InlineIfLambda>] subtract: ('s -> 'k -> 'v -> 's) ->
    zero: 's ->
    mapValue: amap<'k, 'v> ->
      aval<'s>
      when 'k: equality

  /// <summary>
  /// Adaptively folds the map with a partially invertible <c>trySubtract</c>:
  /// removals that cannot be inverted recompute the whole fold (FDA
  /// <c>AMap.foldHalfGroup</c> parity).
  /// </summary>
  val inline foldHalfGroup:
    [<InlineIfLambda>] add: ('s -> 'k -> 'v -> 's) ->
    [<InlineIfLambda>] trySubtract: ('s -> 'k -> 'v -> 's voption) ->
    zero: 's ->
    mapValue: amap<'k, 'v> ->
      aval<'s>
      when 'k: equality

  /// <summary>
  /// Adaptively sums the mapped entries (FDA <c>AMap.sumBy</c> parity).
  /// </summary>
  val inline sumBy<'k, 'v, ^u
    when 'k: equality
    and ^u: (static member Zero: ^u)
    and ^u: (static member (+): ^u * ^u -> ^u)
    and ^u: (static member (-): ^u * ^u -> ^u)> :
    [<InlineIfLambda>] mapping: ('k -> 'v -> ^u) ->
    mapValue: amap<'k, 'v> ->
      aval< ^u >
      when 'k: equality

  /// <summary>
  /// Adaptively gets the number of entries. Incremental: an update of an
  /// existing key does not re-evaluate this value or its dependents.
  /// </summary>
  val inline count: mapValue: amap<'K, 'V> -> aval<int> when 'K: equality

  /// <summary>
  /// Adaptively averages the mapped entries (needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>). The average is sum/count.
  /// </summary>
  val inline averageBy<'k, 'v, ^u
    when 'k: equality
    and ^u: (static member DivideByInt: ^u * int -> ^u)
    and ^u: (static member Zero: ^u)
    and ^u: (static member (+): ^u * ^u -> ^u)
    and ^u: (static member (-): ^u * ^u -> ^u)> :
    [<InlineIfLambda>] mapping: ('k -> 'v -> ^u) ->
    mapValue: amap<'k, 'v> ->
      aval< ^u >
      when 'k: equality

  /// <summary>
  /// Adaptively tests if the map is empty. Incremental: only a change that
  /// crosses the empty/non-empty boundary re-evaluates this value or its
  /// dependents.
  /// </summary>
  val inline isEmpty: mapValue: amap<'K, 'V> -> aval<bool> when 'K: equality

  /// <summary>Adaptively tests if any entry satisfies the predicate.</summary>
  val inline exists:
    [<InlineIfLambda>] predicate: ('K -> 'V -> bool) ->
    mapValue: amap<'K, 'V> ->
      aval<bool>
      when 'K: equality

  /// <summary>Adaptively tests if every entry satisfies the predicate.</summary>
  val inline forall:
    [<InlineIfLambda>] predicate: ('K -> 'V -> bool) ->
    mapValue: amap<'K, 'V> ->
      aval<bool>
      when 'K: equality

  /// <summary>Adaptively counts the entries that satisfy the predicate.</summary>
  val inline countBy:
    [<InlineIfLambda>] predicate: ('K -> 'V -> bool) ->
    mapValue: amap<'K, 'V> ->
      aval<int>
      when 'K: equality

  /// <summary>
  /// Adaptively reduces the map after mapping every entry to an adaptive
  /// value (the AMap counterpart of <c>ASet.reduceByA</c>). The mapping
  /// produces distinct pairs <c>struct (k, x)</c>, so duplicate mapped
  /// values keep their multiplicity (a plain mapA would deduplicate them);
  /// the reduction projects the value side.
  /// </summary>
  val inline reduceByA:
    reduction: AdaptiveReduction<'U, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U>) ->
    mapValue: amap<'K, 'V> ->
      aval<'v>
      when 'K: equality

  /// <summary>Adaptively counts the entries whose predicate aval holds <c>true</c> (the AMap counterpart of <c>ASet.countByA</c>).</summary>
  val inline countByA:
    [<InlineIfLambda>] predicate: ('K -> 'V -> aval<bool>) ->
    mapValue: amap<'K, 'V> ->
      aval<int>
      when 'K: equality

  /// <summary>Adaptively tests if any entry's predicate aval holds <c>true</c> (the AMap counterpart of <c>ASet.existsA</c>).</summary>
  val inline existsA:
    [<InlineIfLambda>] predicate: ('K -> 'V -> aval<bool>) ->
    mapValue: amap<'K, 'V> ->
      aval<bool>
      when 'K: equality

  /// <summary>Adaptively tests if every entry's predicate aval holds <c>true</c> (the AMap counterpart of <c>ASet.forallA</c>).</summary>
  val inline forallA:
    [<InlineIfLambda>] predicate: ('K -> 'V -> aval<bool>) ->
    mapValue: amap<'K, 'V> ->
      aval<bool>
      when 'K: equality

  /// <summary>Adaptively sums the avals mapped from the entries (the AMap counterpart of <c>ASet.sumByA</c>).</summary>
  val inline sumByA<'K, 'V, ^U
    when 'K: equality
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval< ^U >) ->
    mapValue: amap<'K, 'V> ->
      aval< ^U >
      when 'K: equality

  /// <summary>
  /// Adaptively averages the avals mapped from the entries (needs a numeric
  /// type with <c>DivideByInt</c>, e.g. <c>float</c>; the AMap counterpart
  /// of <c>ASet.averageByA</c>).
  /// </summary>
  val inline averageByA<'K, 'V, ^U
    when 'K: equality
    and ^U: (static member DivideByInt: ^U * int -> ^U)
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval< ^U >) ->
    mapValue: amap<'K, 'V> ->
      aval< ^U >
      when 'K: equality

  /// <summary>
  /// Adaptively gets the minimum of the avals mapped from the entries, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family; AMap has no plain <c>tryMin</c>, this mirrors the ASet/AList
  /// members for family symmetry).
  /// </summary>
  val inline tryMinA:
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U>) ->
    mapValue: amap<'K, 'V> ->
      aval<'U voption>
      when 'K: equality and 'U: comparison

  /// <summary>
  /// Adaptively gets the maximum of the avals mapped from the entries, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family; AMap has no plain <c>tryMax</c>, this mirrors the ASet/AList
  /// members for family symmetry).
  /// </summary>
  val inline tryMaxA:
    [<InlineIfLambda>] mapping: ('K -> 'V -> aval<'U>) ->
    mapValue: amap<'K, 'V> ->
      aval<'U voption>
      when 'K: equality and 'U: comparison

  /// <summary>
  /// Adaptively looks up the key: the value, or <c>ValueNone</c> when the
  /// key is absent. The lookup is per-key precise (O(1) on read) for a
  /// direct changeable source: a write to an unrelated key does not
  /// re-evaluate this value or its dependents. On a derived source the
  /// branch re-evaluates at most once per upstream change (pull-lazy: the
  /// per-key gate runs at the next read's drain).
  /// </summary>
  val inline tryFind:
    key: 'K -> mapValue: amap<'K, 'V> -> aval<'V voption> when 'K: equality

  /// <summary>
  /// Adaptively looks up the key. Reading the value throws
  /// <see cref="KeyNotFoundException"/> when the key is absent. Per-key
  /// precise, like <see cref="tryFind"/>.
  /// </summary>
  val inline find:
    key: 'K -> mapValue: amap<'K, 'V> -> aval<'V> when 'K: equality

  /// <summary>A constant map with a single entry.</summary>
  val inline single: key: 'K -> value: 'V -> amap<'K, 'V> when 'K: equality

  /// <summary>
  /// Materializes the map as an adaptive value. Every change materializes a
  /// new immutable <see cref="FrozenDictionary&lt;'K,'V&gt;"/> (the retain
  /// boundary, like <see cref="force"/>); the value is safe to retain.
  /// </summary>
  val inline toAVal:
    mapValue: amap<'K, 'V> -> aval<FrozenDictionary<'K, 'V>> when 'K: equality

  /// <summary>
  /// Returns a transient view of the current state. Valid only until the next
  /// write on the owner thread; do not retain or mutate it. Use
  /// <see cref="force"/> to materialize a snapshot that is safe to retain.
  /// </summary>
  val inline getValue:
    mapValue: amap<'K, 'V> -> IReadOnlyDictionary<'K, 'V> when 'K: equality

  /// <summary>
  /// Materializes the current state as an immutable
  /// <see cref="FrozenDictionary&lt;'K,'V&gt;"/>. This is the only collection
  /// operation that allocates; the result is safe to retain and the library
  /// never touches it again. Runs the pending delta processing (drain) first.
  /// </summary>
  val inline force:
    mapValue: amap<'K, 'V> -> FrozenDictionary<'K, 'V> when 'K: equality

  /// <summary>Materializes the F# <c>Map</c> counterpart (sorted, structural equality).</summary>
  val inline toMap: mapValue: amap<'K, 'V> -> Map<'K, 'V> when 'K: comparison

/// <summary>Operations on changeable maps.</summary>
module CMap =
  /// <summary>An empty changeable map.</summary>
  val inline empty<'K, 'V when 'K: equality> : cmap<'K, 'V> when 'K: equality
  /// <summary>A changeable map with the given entries.</summary>
  val inline ofSeq: items: ('K * 'V) seq -> cmap<'K, 'V> when 'K: equality

  /// <summary>Adds or updates an entry. No-op when the value is unchanged.</summary>
  val inline addOrUpdate:
    key: 'K -> value: 'V -> mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>Removes an entry. No-op when absent.</summary>
  val inline remove: key: 'K -> mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>
  /// Posts an add or update (the <c>cval.Post</c> handoff pattern): queues
  /// the operation and returns immediately. Safe from any thread. The owner
  /// thread applies the queued operations at the next graph operation
  /// (reads and writes auto-drain) or at <c>Posting.pump</c>, as one batch:
  /// one net delta, one notification delivery. A burst is coalesced into a
  /// single handoff.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CMap.postAddOrUpdate key value map
  /// // owner thread: the next read applies the post automatically
  /// let view = AMap.force map
  /// </code>
  /// </example>
  val inline postAddOrUpdate:
    key: 'K -> value: 'V -> mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>Posts a remove. Safe from any thread. See <see cref="postAddOrUpdate"/> for the application contract.</summary>
  val inline postRemove:
    key: 'K -> mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>
  /// Posts a full replace. Safe from any thread. See
  /// <see cref="postAddOrUpdate"/> for the application contract; a posted
  /// replace supersedes the other ops of the same pending batch (the
  /// transaction semantics of <see cref="set"/>). The content is passed as
  /// a seq so the posting thread allocates nothing: convert a <c>Map</c>
  /// with <c>Map.toSeq</c> at the call site when needed.
  /// </summary>
  val inline postSet:
    value: ('K * 'V) seq -> mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>
  /// Posts a clear (a full replace with the empty map). Safe from any
  /// thread. See <see cref="postAddOrUpdate"/> for the application
  /// contract.
  /// </summary>
  val inline postClear: mapValue: cmap<'K, 'V> -> unit when 'K: equality

  /// <summary>Replaces the whole map.</summary>
  val inline set:
    value: Map<'K, 'V> -> mapValue: cmap<'K, 'V> -> unit when 'K: comparison

  /// <summary>Tests whether the key is present (FDA <c>cmap.ContainsKey</c> parity).</summary>
  val inline containsKey:
    key: 'K -> mapValue: cmap<'K, 'V> -> bool when 'K: equality

  /// <summary>Gets the value for the key, or <c>ValueNone</c> when absent (FDA <c>cmap.TryGetValue</c> parity).</summary>
  val inline tryGetValue:
    key: 'K -> mapValue: cmap<'K, 'V> -> 'V voption when 'K: equality

  /// <summary>Gets the value for the key (FDA <c>cmap.Item</c> parity; <see cref="KeyNotFoundException"/> when absent).</summary>
  val inline item: key: 'K -> mapValue: cmap<'K, 'V> -> 'V when 'K: equality

  /// <summary>
  /// Replaces the whole map and returns whether the content changed (FDA
  /// <c>cmap.UpdateTo</c> parity; deviation: FDA merges with init/update, we
  /// replace, matching <see cref="set"/>). Inside an active transaction with
  /// pending writes, compares against the pending map instead of the committed
  /// map. An equal target marks nothing.
  /// </summary>
  val inline updateTo:
    target: ('K * 'V) seq -> mapValue: cmap<'K, 'V> -> bool when 'K: equality

  /// <summary>
  /// Applies a batch of map operations (FDA <c>cmap.Perform</c> parity). The
  /// batch is applied atomically: sinks receive one net delta.
  /// </summary>
  val perform:
    delta: MapDeltaBuilder<'K, 'V> -> mapValue: cmap<'K, 'V> -> unit
      when 'K: equality

  /// <summary>Removes all entries (FDA <c>cmap.Clear</c> parity; one atomic batch).</summary>
  val inline clear: mapValue: cmap<'K, 'V> -> unit when 'K: equality
  /// <summary>Views the changeable map as an adaptive map.</summary>
  val inline value: mapValue: cmap<'K, 'V> -> amap<'K, 'V> when 'K: equality

  /// <summary>Materializes the current state as an immutable snapshot.</summary>
  val inline force:
    mapValue: cmap<'K, 'V> -> FrozenDictionary<'K, 'V> when 'K: equality

  /// <summary>Materializes the F# <c>Map</c> counterpart.</summary>
  val inline toMap: mapValue: cmap<'K, 'V> -> Map<'K, 'V> when 'K: comparison

/// <summary>Operations on adaptive lists (docs/ALIST-DESIGN.md §4).</summary>
module AList =
  /// <summary>An empty adaptive list (FDA <c>AList.empty</c> parity).</summary>
  val empty<'T> : alist<'T>
  /// <summary>An adaptive list over fixed, immutable items.</summary>
  val inline ofSeq: items: 'T seq -> alist<'T>
  /// <summary>An adaptive list over a fixed array.</summary>
  val inline ofArray: items: 'T array -> alist<'T>
  /// <summary>An adaptive list over a fixed list.</summary>
  val inline ofList: items: 'T list -> alist<'T>
  /// <summary>An adaptive list over a fixed ResizeArray.</summary>
  val inline ofResizeArray: items: ResizeArray<'T> -> alist<'T>
  /// <summary>A constant list with a single element.</summary>
  val inline single: value: 'T -> alist<'T>
  /// <summary>
  /// An adaptive list whose content is fixed but computed lazily, once, at
  /// first read (FDA parity: the create function runs at most once).
  /// </summary>
  val inline constant: create: (unit -> ResizeArray<'T>) -> alist<'T>

  /// <summary>Alias of <see cref="constant"/> (FDA parity: delay is constant).</summary>
  val inline delay:
    [<InlineIfLambda>] create: (unit -> ResizeArray<'T>) -> alist<'T>

  /// <summary>Maps every element of the list.</summary>
  val inline map:
    [<InlineIfLambda>] f: ('T -> 'U) -> list: alist<'T> -> alist<'U>

  /// <summary>Maps every element, keeping only the ones the mapping returns a value for.</summary>
  val inline choose:
    [<InlineIfLambda>] f: ('T -> 'U option) -> list: alist<'T> -> alist<'U>

  /// <summary>Maps every element, keeping only the ones the mapping returns a value for (voption form).</summary>
  val inline chooseV:
    [<InlineIfLambda>] f: ('T -> 'U voption) -> list: alist<'T> -> alist<'U>

  /// <summary>Keeps the elements that satisfy the predicate.</summary>
  val inline filter:
    [<InlineIfLambda>] predicate: ('T -> bool) -> list: alist<'T> -> alist<'T>

  /// <summary>
  /// Maps every element, passing the input position to the mapping (FDA
  /// <c>AList.mapi</c> parity; the index is the <c>int</c> input position,
  /// the positional deviation per ALIST-DESIGN §5).
  /// </summary>
  val inline mapi:
    [<InlineIfLambda>] f: (int -> 'T -> 'U) -> list: alist<'T> -> alist<'U>

  /// <summary>Keeps the entries whose index-aware mapping returns a value (FDA <c>AList.choosei</c> parity).</summary>
  val inline choosei:
    [<InlineIfLambda>] f: (int -> 'T -> 'U option) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>Keeps the entries whose index-aware mapping returns a value (the voption counterpart of <see cref="choosei"/>).</summary>
  val inline chooseiV:
    [<InlineIfLambda>] f: (int -> 'T -> 'U voption) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>Keeps the elements whose index-aware predicate holds (FDA <c>AList.filteri</c> parity).</summary>
  val inline filteri:
    [<InlineIfLambda>] predicate: (int -> 'T -> bool) ->
    list: alist<'T> ->
      alist<'T>

  /// <summary>
  /// An adaptive list of the elements paired with their input positions
  /// (FDA <c>AList.indexed</c> parity; struct pair, the library convention;
  /// the position is the <c>int</c> input position).
  /// </summary>
  val inline indexed: list: alist<'T> -> alist<struct (int * 'T)>

  /// <summary>
  /// Adaptively maps every element of the list to an adaptive value (FDA
  /// <c>AList.mapA</c> parity). The output follows the aval returned for
  /// each element; writes to the avals deliver targeted deltas.
  /// </summary>
  val inline mapA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) -> list: alist<'T> -> alist<'U>

  /// <summary>
  /// Adaptively maps every element of the list to an adaptive value, keeping
  /// only the elements whose aval holds <c>Some</c> (FDA
  /// <c>AList.chooseA</c> parity).
  /// </summary>
  val inline chooseA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U option>) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>
  /// The voption counterpart of <see cref="chooseA"/>: the mapping returns
  /// <c>aval&lt;'U voption&gt;</c> directly, without the option-to-voption
  /// wrapper node per element (the no-allocation path).
  /// </summary>
  val inline chooseAV:
    [<InlineIfLambda>] mapping: ('T -> aval<'U voption>) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>
  /// Adaptively keeps the elements whose predicate aval holds <c>true</c>
  /// (FDA <c>AList.filterA</c> parity).
  /// </summary>
  val inline filterA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    list: alist<'T> ->
      alist<'T>

  /// <summary>
  /// Adaptively maps every element of the list to an adaptive value, passing
  /// the input position to the mapping (FDA <c>AList.mapiA</c> parity;
  /// FDA passes an <c>Index</c>, we pass the <c>int</c> position).
  /// </summary>
  val inline mapiA:
    [<InlineIfLambda>] mapping: (int -> 'T -> aval<'U>) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>
  /// Adaptively maps every element of the list to an adaptive value, keeping
  /// only the elements whose aval holds <c>Some</c>, passing the input
  /// position to the mapping (FDA <c>AList.chooseiA</c> parity).
  /// </summary>
  val inline chooseiA:
    [<InlineIfLambda>] mapping: (int -> 'T -> aval<'U option>) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>
  /// The voption counterpart of <see cref="chooseiA"/>: the mapping returns
  /// <c>aval&lt;'U voption&gt;</c> directly, without the option-to-voption
  /// wrapper node per element (the no-allocation path).
  /// </summary>
  val inline chooseiAV:
    [<InlineIfLambda>] mapping: (int -> 'T -> aval<'U voption>) ->
    list: alist<'T> ->
      alist<'U>

  /// <summary>
  /// Adaptively keeps the elements whose predicate aval holds <c>true</c>,
  /// passing the input position to the predicate (FDA <c>AList.filteriA</c>
  /// parity).
  /// </summary>
  val inline filteriA:
    [<InlineIfLambda>] predicate: (int -> 'T -> aval<bool>) ->
    list: alist<'T> ->
      alist<'T>

  /// <summary>The concatenation of two lists (FDA <c>AList.append</c> parity).</summary>
  val inline append: left: alist<'T> -> right: alist<'T> -> alist<'T>
  /// <summary>
  /// Returns a transient view of the current state. Valid only until the next
  /// write on the owner thread; do not retain or mutate it. Use
  /// <see cref="force"/> to materialize a snapshot that is safe to retain.
  /// </summary>
  val inline getValue: list: alist<'T> -> IReadOnlyList<'T>
  /// <summary>
  /// Materializes the current state as a fresh array. This is the only list
  /// operation that allocates; the result is safe to retain and the library
  /// never touches it again. Runs the pending delta processing (drain) first.
  /// There is no <c>FrozenList</c> in <c>System.Collections.Frozen</c> on
  /// net8/net10, so the array is the retain boundary (docs/ALIST-DESIGN.md
  /// §3.3).
  /// </summary>
  val inline force: list: alist<'T> -> 'T array
  /// <summary>Materializes the F# <c>list</c> counterpart.</summary>
  val inline toList: list: alist<'T> -> 'T list
  /// <summary>Materializes the array counterpart.</summary>
  val inline toArray: list: alist<'T> -> 'T array
  /// <summary>Adaptively gets the number of elements.</summary>
  val inline count: list: alist<'T> -> aval<int>
  /// <summary>
  /// Adaptively tests if the list is empty. Incremental: only a change that
  /// crosses the empty/non-empty boundary re-evaluates this value or its
  /// dependents.
  /// </summary>
  val inline isEmpty: list: alist<'T> -> aval<bool>

  /// <summary>
  /// Adaptively reduces the list with the given <see cref="AdaptiveReduction"/>
  /// (FDA <c>AList.reduce</c> parity). The reduction state is maintained per
  /// delta; a reduction that cannot invert a removal recomputes (e.g.
  /// <see cref="AdaptiveReduction.fold"/>). Order-sensitive reductions are
  /// the caller's contract (the add/sub must be delta-consistent).
  /// </summary>
  val inline reduce:
    reduction: AdaptiveReduction<'a, 's, 'v> -> list: alist<'a> -> aval<'v>

  /// <summary>
  /// Maps every element, then reduces the mapped values with the given
  /// <see cref="AdaptiveReduction"/> (FDA <c>AList.reduceBy</c> parity). The
  /// mapping runs per delta entry.
  /// </summary>
  val inline reduceBy:
    reduction: AdaptiveReduction<'b, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('a -> 'b) ->
    list: alist<'a> ->
      aval<'v>

  /// <summary>
  /// Adaptively folds the list with <c>add</c>; every removal recomputes the
  /// whole fold (FDA <c>AList.fold</c> parity).
  /// </summary>
  val inline fold:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    zero: 's ->
    list: alist<'a> ->
      aval<'s>

  /// <summary>
  /// Adaptively folds the list with an invertible <c>subtract</c>: removals
  /// update the state without a recompute (FDA <c>AList.foldGroup</c>
  /// parity; the add/sub must be delta-consistent, see
  /// <see cref="reduce"/>).
  /// </summary>
  val inline foldGroup:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    [<InlineIfLambda>] subtract: ('s -> 'a -> 's) ->
    zero: 's ->
    list: alist<'a> ->
      aval<'s>

  /// <summary>
  /// Adaptively folds the list with a partially invertible
  /// <c>trySubtract</c>: removals that cannot be inverted recompute the
  /// whole fold (FDA <c>AList.foldHalfGroup</c> parity).
  /// </summary>
  val inline foldHalfGroup:
    [<InlineIfLambda>] add: ('s -> 'a -> 's) ->
    [<InlineIfLambda>] trySubtract: ('s -> 'a -> 's voption) ->
    zero: 's ->
    list: alist<'a> ->
      aval<'s>

  /// <summary>Adaptively tests if any element satisfies the predicate (FDA <c>AList.exists</c> parity).</summary>
  val inline exists:
    [<InlineIfLambda>] predicate: ('T -> bool) -> list: alist<'T> -> aval<bool>

  /// <summary>Adaptively tests if every element satisfies the predicate (FDA <c>AList.forall</c> parity).</summary>
  val inline forall:
    [<InlineIfLambda>] predicate: ('T -> bool) -> list: alist<'T> -> aval<bool>

  /// <summary>Adaptively counts the elements that satisfy the predicate (FDA <c>AList.countBy</c> parity).</summary>
  val inline countBy:
    [<InlineIfLambda>] predicate: ('T -> bool) -> list: alist<'T> -> aval<int>

  /// <summary>Adaptively gets the minimum element, or <c>ValueNone</c> when empty (FDA <c>AList.tryMin</c> parity).</summary>
  val inline tryMin: list: alist<'T> -> aval<'T voption> when 'T: comparison
  /// <summary>Adaptively gets the maximum element, or <c>ValueNone</c> when empty (FDA <c>AList.tryMax</c> parity).</summary>
  val inline tryMax: list: alist<'T> -> aval<'T voption> when 'T: comparison

  /// <summary>Adaptively sums the elements (FDA <c>AList.sum</c> parity; needs an additive numeric type).</summary>
  val inline sum< ^T
    when ^T: (static member Zero: ^T)
    and ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member (-): ^T * ^T -> ^T)> :
    list: alist< ^T > -> aval< ^T >

  /// <summary>Adaptively sums the mapped elements (FDA <c>AList.sumBy</c> parity).</summary>
  val inline sumBy<'T, ^U
    when ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('T -> ^U) -> list: alist<'T> -> aval< ^U >

  /// <summary>
  /// Adaptively averages the elements (needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>; FDA <c>AList.average</c> parity).
  /// </summary>
  val inline average< ^T
    when ^T: (static member DivideByInt: ^T * int -> ^T)
    and ^T: (static member Zero: ^T)
    and ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member (-): ^T * ^T -> ^T)> :
    list: alist< ^T > -> aval< ^T >

  /// <summary>
  /// Adaptively averages the mapped elements (needs a numeric type with
  /// <c>DivideByInt</c>, e.g. <c>float</c>; FDA <c>AList.averageBy</c> parity).
  /// </summary>
  val inline averageBy<'T, ^U
    when ^U: (static member DivideByInt: ^U * int -> ^U)
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('T -> ^U) -> list: alist<'T> -> aval< ^U >

  /// <summary>
  /// Adaptively reduces the list after mapping every element to an adaptive
  /// value (the AList counterpart of <c>ASet.reduceByA</c>). The mapped
  /// values keep their multiplicity (a list has no deduplication).
  /// </summary>
  val inline reduceByA:
    reduction: AdaptiveReduction<'U, 's, 'v> ->
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    list: alist<'T> ->
      aval<'v>

  /// <summary>Adaptively counts the elements whose predicate aval holds <c>true</c> (the AList counterpart of <c>ASet.countByA</c>).</summary>
  val inline countByA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    list: alist<'T> ->
      aval<int>

  /// <summary>Adaptively tests if any element's predicate aval holds <c>true</c> (the AList counterpart of <c>ASet.existsA</c>).</summary>
  val inline existsA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    list: alist<'T> ->
      aval<bool>

  /// <summary>Adaptively tests if every element's predicate aval holds <c>true</c> (the AList counterpart of <c>ASet.forallA</c>).</summary>
  val inline forallA:
    [<InlineIfLambda>] predicate: ('T -> aval<bool>) ->
    list: alist<'T> ->
      aval<bool>

  /// <summary>Adaptively sums the avals mapped from the elements (the AList counterpart of <c>ASet.sumByA</c>).</summary>
  val inline sumByA<'T, ^U
    when ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('T -> aval< ^U >) ->
    list: alist<'T> ->
      aval< ^U >

  /// <summary>
  /// Adaptively averages the avals mapped from the elements (needs a
  /// numeric type with <c>DivideByInt</c>, e.g. <c>float</c>; the AList
  /// counterpart of <c>ASet.averageByA</c>).
  /// </summary>
  val inline averageByA<'T, ^U
    when ^U: (static member DivideByInt: ^U * int -> ^U)
    and ^U: (static member Zero: ^U)
    and ^U: (static member (+): ^U * ^U -> ^U)
    and ^U: (static member (-): ^U * ^U -> ^U)> :
    [<InlineIfLambda>] mapping: ('T -> aval< ^U >) ->
    list: alist<'T> ->
      aval< ^U >

  /// <summary>
  /// Adaptively gets the minimum of the avals mapped from the elements, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family, mirroring <see cref="tryMin"/>).
  /// </summary>
  val inline tryMinA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    list: alist<'T> ->
      aval<'U voption>
      when 'U: comparison

  /// <summary>
  /// Adaptively gets the maximum of the avals mapped from the elements, or
  /// <c>ValueNone</c> when empty (the voption counterpart of the <c>*A</c>
  /// family, mirroring <see cref="tryMax"/>).
  /// </summary>
  val inline tryMaxA:
    [<InlineIfLambda>] mapping: ('T -> aval<'U>) ->
    list: alist<'T> ->
      aval<'U voption>
      when 'U: comparison

  /// <summary>
  /// An adaptive list over an adaptive value of a sequence (FDA
  /// <c>AList.ofAVal</c> parity). Every change of the value replaces the
  /// whole state and emits the positional diff as the delta.
  /// </summary>
  val inline ofAVal<'T, 'S when 'S :> seq<'T>> : value: aval<'S> -> alist<'T>

  /// <summary>
  /// An adaptive list generated from a count and a generator (FDA
  /// <c>AList.init</c> parity). The list is rebuilt when the count changes.
  /// </summary>
  val inline init:
    [<InlineIfLambda>] f: (int -> 'T) -> count: aval<int> -> alist<'T>

  /// <summary>
  /// An adaptive numeric range as a list (FDA <c>AList.range</c> parity).
  /// The list is rebuilt when either bound changes; the bounds are inclusive.
  /// </summary>
  val inline range< ^T
    when ^T: (static member (+): ^T * ^T -> ^T)
    and ^T: (static member One: ^T)
    and ^T: comparison> : min: aval< ^T > -> max: aval< ^T > -> alist< ^T >

  /// <summary>
  /// Adaptively looks up the element at the given position (FDA
  /// <c>AList.tryAt</c> parity; the position is the <c>int</c> input
  /// position, the positional deviation).
  /// </summary>
  /// <summary>
  /// Adaptively looks up the element at the given position (FDA
  /// <c>AList.tryAt</c> parity; the position is the <c>int</c> input
  /// position, the positional deviation). Per-position precise (O(1) on
  /// read) for a direct changeable source: an op that does not touch the
  /// position (an insert or remove after it, an update elsewhere) does not
  /// re-evaluate this value or its dependents. On a derived source the
  /// branch re-evaluates at most once per upstream change (pull-lazy: the
  /// gate runs at the next read's drain).
  /// </summary>
  val inline tryAt: index: int -> list: alist<'T> -> aval<'T voption>
  /// <summary>Alias of <see cref="tryAt"/> (FDA parity name; both take the <c>int</c> position).</summary>
  val inline tryGet: index: int -> list: alist<'T> -> aval<'T voption>
  /// <summary>
  /// Adaptively gets the first element, or <c>ValueNone</c> when empty (FDA
  /// <c>AList.tryFirst</c> parity). Per-position precise, like
  /// <see cref="tryAt"/>.
  /// </summary>
  val inline tryFirst: list: alist<'T> -> aval<'T voption>
  /// <summary>
  /// Adaptively gets the last element, or <c>ValueNone</c> when empty (FDA
  /// <c>AList.tryLast</c> parity). Per-position precise: only an op that
  /// changes the last element (append, remove or update of the last
  /// element) re-evaluates this value or its dependents.
  /// </summary>
  val inline tryLast: list: alist<'T> -> aval<'T voption>
  /// <summary>
  /// Materializes the list as an adaptive value. Every change materializes a
  /// new array (the retain boundary, like <see cref="force"/>); the value
  /// is safe to retain (FDA <c>AList.toAVal</c> parity, as <c>aval&lt;'T[]&gt;</c>,
  /// the positional deviation).
  /// </summary>
  val inline toAVal: list: alist<'T> -> aval<'T array>
  /// <summary>
  /// An adaptive set of the list's elements, deduplicated (FDA
  /// <c>AList.toASet</c> parity). An element leaves the output only when its
  /// last occurrence leaves.
  /// </summary>
  val inline toASet: list: alist<'T> -> aset<'T> when 'T: equality

  /// <summary>
  /// An adaptive set of the elements paired with their input positions
  /// (FDA <c>AList.toIndexedASet</c> parity; struct pairs, the library
  /// convention).
  /// </summary>
  val inline toIndexedASet:
    list: alist<'T> -> aset<struct (int * 'T)> when 'T: equality

  /// <summary>
  /// An adaptive list of a set's elements (FDA <c>AList.ofASet</c> parity,
  /// poll node). The order is the set's iteration order, stable while the
  /// set does not change.
  /// </summary>
  val inline ofASet: set: aset<'T> -> alist<'T> when 'T: equality
  /// <summary>
  /// Reverses the list (FDA <c>AList.rev</c> parity, poll node).
  /// </summary>
  val inline rev: list: alist<'T> -> alist<'T>

  /// <summary>
  /// Adaptively maps over the given value and returns the resulting list
  /// (FDA <c>AList.bind</c> parity). When the value changes, <c>mapping</c>
  /// selects the new inner list; the output is rebuilt on any change (the
  /// value's or the inner list's), emitting the positional diff.
  /// </summary>
  val inline bind:
    [<InlineIfLambda>] mapping: ('T -> alist<'U>) ->
    value: aval<'T> ->
      alist<'U>

  /// <summary>
  /// Adaptively maps over the two values and returns the resulting list
  /// (FDA <c>AList.bind2</c> parity). Composed as one bind over the mapped
  /// pair (the ASet lesson: nested binds miss the inner bind's swap, which
  /// signals by version only, not by delta).
  /// </summary>
  val inline bind2:
    [<InlineIfLambda>] mapping: ('A -> 'B -> alist<'C>) ->
    a: aval<'A> ->
    b: aval<'B> ->
      alist<'C>

  /// <summary>
  /// Adaptively maps over the three values and returns the resulting list
  /// (FDA <c>AList.bind3</c> parity).
  /// </summary>
  val inline bind3:
    [<InlineIfLambda>] mapping: ('A -> 'B -> 'C -> alist<'D>) ->
    a: aval<'A> ->
    b: aval<'B> ->
    c: aval<'C> ->
      alist<'D>

  /// <summary>
  /// Concatenates a fixed sequence of lists (FDA <c>AList.concat</c> parity,
  /// poll node; generalizes <see cref="append"/>).
  /// </summary>
  val inline concat: lists: #seq<alist<'T>> -> alist<'T>

  /// <summary>
  /// The window <c>[offset, offset + count)</c> of the list (FDA
  /// <c>AList.subA</c> parity, poll node; the bounds are adaptive).
  /// </summary>
  val inline subA:
    offset: aval<int> -> count: aval<int> -> list: alist<'T> -> alist<'T>

  /// <summary>The window <c>[offset, offset + count)</c> of the list (FDA <c>AList.sub</c> parity).</summary>
  val inline sub: offset: int -> count: int -> list: alist<'T> -> alist<'T>
  /// <summary>The first <c>count</c> elements (FDA <c>AList.takeA</c> parity).</summary>
  val inline takeA: count: aval<int> -> list: alist<'T> -> alist<'T>
  /// <summary>The first <c>count</c> elements (FDA <c>AList.take</c> parity).</summary>
  val inline take: count: int -> list: alist<'T> -> alist<'T>
  /// <summary>All elements after the first <c>count</c> (FDA <c>AList.skipA</c> parity).</summary>
  val inline skipA: count: aval<int> -> list: alist<'T> -> alist<'T>
  /// <summary>All elements after the first <c>count</c> (FDA <c>AList.skip</c> parity).</summary>
  val inline skip: count: int -> list: alist<'T> -> alist<'T>

  /// <summary>
  /// Sorts the list with the given comparison (FDA <c>AList.sortWith</c>
  /// parity, stable, poll node).
  /// </summary>
  val inline sortWith:
    [<InlineIfLambda>] comparer: ('T -> 'T -> int) ->
    list: alist<'T> ->
      alist<'T>

  /// <summary>Sorts the list ascending (FDA <c>AList.sort</c> parity, stable, poll node).</summary>
  val inline sort: list: alist<'T> -> alist<'T> when 'T: comparison
  /// <summary>Sorts the list descending (FDA <c>AList.sortDescending</c> parity, stable, poll node).</summary>
  val inline sortDescending: list: alist<'T> -> alist<'T> when 'T: comparison

  /// <summary>
  /// Sorts the list by the keys given by the projection (FDA
  /// <c>AList.sortBy</c> parity, stable, poll node).
  /// </summary>
  val inline sortBy:
    [<InlineIfLambda>] f: ('T -> 'K) -> list: alist<'T> -> alist<'T>
      when 'K: comparison

  /// <summary>
  /// Sorts the list by the keys given by the projection, passing the input
  /// position to the projection (FDA <c>AList.sortByi</c> parity, stable,
  /// poll node; the index is the <c>int</c> input position).
  /// </summary>
  val inline sortByi:
    [<InlineIfLambda>] f: (int -> 'T -> 'K) -> list: alist<'T> -> alist<'T>
      when 'K: comparison

  /// <summary>Sorts the list by the keys given by the projection, descending (FDA <c>AList.sortByDescending</c> parity).</summary>
  val inline sortByDescending:
    [<InlineIfLambda>] f: ('T -> 'K) -> list: alist<'T> -> alist<'T>
      when 'K: comparison

  /// <summary>Sorts the list by the keys given by the projection, descending, index-aware (FDA <c>AList.sortByDescendingi</c> parity).</summary>
  val inline sortByDescendingi:
    [<InlineIfLambda>] f: (int -> 'T -> 'K) -> list: alist<'T> -> alist<'T>
      when 'K: comparison

  /// <summary>
  /// An adaptive list of adjacent pairs (FDA <c>AList.pairwise</c> parity,
  /// poll node; struct pairs, the library convention).
  /// </summary>
  val inline pairwise: list: alist<'T> -> alist<struct ('T * 'T)>
  /// <summary>
  /// An adaptive list of adjacent pairs, with the last element paired with
  /// the first (FDA <c>AList.pairwiseCyclic</c> parity, poll node).
  /// </summary>
  val inline pairwiseCyclic: list: alist<'T> -> alist<struct ('T * 'T)>

  /// <summary>
  /// Maps every element, disposing the mapped value when the element leaves
  /// its position (FDA <c>AList.mapUse</c> parity). The output is 1:1 with
  /// the input. Disposing the returned disposable disposes all live mapped
  /// values and clears the output.
  /// </summary>
  val inline mapUse:
    [<InlineIfLambda>] mapping: ('T -> 'W) ->
    list: alist<'T> ->
      IDisposable * alist<'W>
      when 'W: equality and 'W :> IDisposable

  /// <summary>
  /// Maps every element, passing the input position to the mapping and
  /// disposing the mapped value when the element leaves its position (FDA
  /// <c>AList.mapUsei</c> parity; the index is the <c>int</c> input
  /// position, the positional deviation).
  /// </summary>
  val inline mapUsei:
    [<InlineIfLambda>] mapping: (int -> 'T -> 'W) ->
    list: alist<'T> ->
      IDisposable * alist<'W>
      when 'W: equality and 'W :> IDisposable

  /// <summary>
  /// Creates an adaptive list from an external snapshot function and an
  /// invalidate handle (FDA <c>AList.ofExternal</c> parity, MAPA-DESIGN
  /// §1.1). The snapshot runs at most once per invalidate, on the next read,
  /// and is diffed against the previous snapshot positionally (prefix/suffix,
  /// the <c>ChangeableList.ApplyDiff</c> algorithm); not invalidated → reads
  /// are O(1) and allocate nothing. The handle is O(1) to call and
  /// thread-safe (a foreign-thread call is posted to the owner context and
  /// applied at the next graph operation).
  /// </summary>
  /// <example>
  /// <code>
  /// let mutable current = ResizeArray [ 1; 2; 3 ]
  /// let list, invalidate = AList.ofExternal (fun () -&gt; current :&gt; IReadOnlyList&lt;_&gt;)
  /// current.RemoveAt 0
  /// invalidate ()
  /// let forced = AList.force list   // [ 2; 3 ]
  /// </code>
  /// </example>
  val inline ofExternal:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlyList<'T>) ->
      alist<'T> * (unit -> unit)
      when 'T: equality

  /// <summary>
  /// An adaptive list driven by a compute function (FDA <c>AList.custom</c>
  /// parity, MAPA-DESIGN §1.3, pull model). The compute receives the current
  /// view and a delta builder; it appends the operations that describe the
  /// change since the previous call (for example, consuming its own event
  /// queue). The operations are positional and applied in order.
  /// </summary>
  /// <example>
  /// <code>
  /// let mutable offset = 0
  /// let list =
  ///     AList.custom (fun view delta -&gt;
  ///         // rebuild the whole view on each poll (the simplest compute)
  ///         if offset &lt;&gt; 0 then
  ///             for i in view.Count - 1 .. -1 .. 0 do
  ///                 delta.Remove i
  ///
  ///             for i in 0 .. view.Count - 1 do
  ///                 delta.Insert(i, i + offset)
  ///
  ///             offset &lt;- 0)
  /// </code>
  /// </example>
  val inline custom:
    [<InlineIfLambda>] compute:
      (IReadOnlyList<'T> -> ListDeltaBuilder<'T> -> unit) ->
      alist<'T>
      when 'T: equality

/// <summary>Operations on changeable lists.</summary>
module CList =
  /// <summary>An empty changeable list.</summary>
  val inline empty<'T> : clist<'T>
  /// <summary>A changeable list with the given items.</summary>
  val inline ofSeq: items: 'T seq -> clist<'T>
  /// <summary>A changeable list with the given items.</summary>
  val inline ofArray: items: 'T array -> clist<'T>
  /// <summary>A changeable list with the given items.</summary>
  val inline ofList: items: 'T list -> clist<'T>
  /// <summary>Appends an element at the end of the list.</summary>
  val inline append: value: 'T -> list: clist<'T> -> unit
  /// <summary>Inserts an element at the start of the list.</summary>
  val inline prepend: value: 'T -> list: clist<'T> -> unit
  /// <summary>Inserts an element before the element currently at the position.</summary>
  val inline insertAt: position: int -> value: 'T -> list: clist<'T> -> unit
  /// <summary>Removes the element currently at the position.</summary>
  val inline removeAt: position: int -> list: clist<'T> -> unit
  /// <summary>Replaces the element currently at the position.</summary>
  val inline updateAt: position: int -> value: 'T -> list: clist<'T> -> unit
  /// <summary>Removes the first occurrence of the value. No-op when absent.</summary>
  val inline remove: value: 'T -> list: clist<'T> -> unit
  /// <summary>
  /// Posts an append (the <c>cval.Post</c> handoff pattern): queues the
  /// operation and returns immediately. Safe from any thread. The owner
  /// thread applies the queued operations at the next graph operation
  /// (reads and writes auto-drain) or at <c>Posting.pump</c>, as one batch:
  /// one delta, one notification delivery. A burst is coalesced into a
  /// single handoff. The positions of the batch refer to the state built by
  /// its earlier ops and are validated when the batch applies.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CList.postAppend item items
  /// // owner thread: the next read applies the post automatically
  /// let view = AList.force items
  /// </code>
  /// </example>
  val inline postAppend: value: 'T -> list: clist<'T> -> unit
  /// <summary>Posts an insert at the start. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postPrepend: value: 'T -> list: clist<'T> -> unit
  /// <summary>Posts an insert before the element currently at the position. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postInsertAt: position: int -> value: 'T -> list: clist<'T> -> unit
  /// <summary>Posts a remove at the position. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postRemoveAt: position: int -> list: clist<'T> -> unit
  /// <summary>Posts a replace at the position. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postUpdateAt: position: int -> value: 'T -> list: clist<'T> -> unit
  /// <summary>Posts a remove of the first occurrence of the value. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postRemove: value: 'T -> list: clist<'T> -> unit
  /// <summary>Posts a clear. Safe from any thread. See <see cref="postAppend"/> for the application contract.</summary>
  val inline postClear: list: clist<'T> -> unit
  /// <summary>
  /// Posts a full replace. Safe from any thread. See <see cref="postAppend"/>
  /// for the application contract; a posted replace supersedes the other ops
  /// of the same pending batch (the transaction semantics of <see cref="set"/>).
  /// </summary>
  val inline postSet: values: 'T seq -> list: clist<'T> -> unit
  /// <summary>Removes all elements.</summary>
  val inline clear: list: clist<'T> -> unit
  /// <summary>Replaces the whole list. Last-wins over the whole batch inside a transaction.</summary>
  val inline set: values: 'T seq -> list: clist<'T> -> unit
  /// <summary>
  /// Replaces the whole list and returns whether the content changed (FDA
  /// <c>clist.UpdateTo</c> parity). Inside an active transaction with pending
  /// writes, compares against the pending list instead of the committed list.
  /// An equal target marks nothing.
  /// </summary>
  val inline updateTo: target: 'T array -> list: clist<'T> -> bool
  /// <summary>
  /// Applies a batch of list operations (FDA <c>clist.Perform</c> parity). The
  /// operations are positional and applied in order; the batch is atomic
  /// (sinks receive one delta).
  /// </summary>
  val perform: delta: ListDeltaBuilder<'T> -> list: clist<'T> -> unit
  /// <summary>Appends all the given elements (FDA <c>clist.AddRange</c> parity; one atomic batch).</summary>
  val inline addRange: items: 'T seq -> list: clist<'T> -> unit
  /// <summary>Views the changeable list as an adaptive list.</summary>
  val inline value: list: clist<'T> -> alist<'T>
  /// <summary>Materializes the current state as an immutable array snapshot.</summary>
  val inline force: list: clist<'T> -> 'T array
  /// <summary>Materializes the F# <c>list</c> counterpart.</summary>
  val inline toList: list: clist<'T> -> 'T list

/// <summary>
/// Slicing for adaptive lists (gap sheet §10.1): <c>list.[a..b]</c>. The
/// bounds are clamped; the slice is the window <c>[a, b]</c> inclusive.
/// </summary>
[<AutoOpen>]
module AListSliceExtensions =
  type IAdaptiveList<'T> with
    /// <summary>
    /// Slicing: <c>list.[a..b]</c> (gap sheet §10.1). The bounds are
    /// clamped; the slice is the window <c>[a, b]</c> inclusive.
    /// </summary>
    /// <example>
    /// <code>
    /// let items = CList.ofSeq [ 0; 1; 2; 3; 4 ]
    /// let middle = (CList.value items).[1..3]   // [ 1; 2; 3 ]
    /// </code>
    /// </example>
    member GetSlice: start: int option * finish: int option -> alist<'T>
