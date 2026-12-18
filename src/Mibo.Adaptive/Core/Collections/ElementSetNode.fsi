namespace Mibo.Adaptive

open System
open System.Collections.Generic

/// <summary>
/// Maps every element of a set to an adaptive value (or chooses/filters, when
/// the aval's value is <c>ValueNone</c> to drop the element). Duplicate
/// output values share one reference count (refcounted set).
/// </summary>
type ElementSetNode<'T, 'U when 'T: equality and 'U: equality> =
  new:
    source: IAdaptiveSet<'T> *
    [<InlineIfLambda>] mapping: ('T -> aval<'U voption>) ->
      ElementSetNode<'T, 'U>

  interface ICommittedVersion
  interface ISetDeltaSink<'T>
  interface IAdaptiveSet<'U>
  interface IDisposable
  interface ISetSinkRegistry
