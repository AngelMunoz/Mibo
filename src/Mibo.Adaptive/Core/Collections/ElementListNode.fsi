namespace Mibo.Adaptive

open System
open System.Collections.Generic

/// <summary>
/// Maps every element of a list to an adaptive value (or chooses/filters,
/// when the aval's value is <c>ValueNone</c> to drop the element).
/// </summary>
/// <remarks>
/// The mapping receives the input position (FDA parity: the <c>i</c>
/// variants; the plain variants ignore it). An update on a non-surviving
/// element that now passes the mapping inserts it into the output; an update
/// on a surviving element that now fails removes it (FDA choose semantics,
/// docs/ALIST-DESIGN.md §3.4).
/// </remarks>
type ElementListNode<'T, 'U> =
  new:
    source: IAdaptiveList<'T> *
    [<InlineIfLambda>] mapping: (int -> 'T -> aval<'U voption>) ->
      ElementListNode<'T, 'U>

  interface IListDeltaSink<'T>
  interface IAdaptiveList<'U>
  interface IDisposable
  interface IListSinkRegistry
