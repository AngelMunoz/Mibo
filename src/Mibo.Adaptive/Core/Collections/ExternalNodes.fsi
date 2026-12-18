namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Threading

/// <summary>
/// An adaptive set whose content is supplied by an external snapshot function,
/// re-read only when invalidated via the handle returned by
/// <c>ASet.ofExternal</c> (FDA <c>ASet.ofExternal</c> parity, MAPA-DESIGN
/// §1.1). The snapshot is materialized into a reused scratch set (the diff
/// helpers require the concrete <see cref="HashSet&lt;'T&gt;"/> so their
/// struct enumerators stay allocation-free); the scratch is refilled only on
/// invalidated polls.
/// </summary>
type ExternalSetNode<'T when 'T: equality> =
  new:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlySet<'T>) ->
      ExternalSetNode<'T>

  member Invalidate: unit -> unit
  interface IPostSource
  interface IAdaptiveSet<'T>
  interface IDisposable
  interface ISetSinkRegistry

/// <summary>
/// An adaptive map whose content is supplied by an external snapshot function,
/// re-read only when invalidated via the handle returned by
/// <c>AMap.ofExternal</c> (FDA <c>AMap.ofExternal</c> parity, MAPA-DESIGN
/// §1.1). The snapshot is materialized into a reused scratch dictionary (the
/// diff helper requires the concrete <see cref="Dictionary&lt;'K,'V&gt;"/> so
/// its struct enumerator stays allocation-free); the scratch is refilled only
/// on invalidated polls.
/// </summary>
type ExternalMapNode<'K, 'V when 'K: equality> =
  new:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlyDictionary<'K, 'V>) ->
      ExternalMapNode<'K, 'V>

  member Invalidate: unit -> unit
  interface IPostSource
  interface IAdaptiveMap<'K, 'V>
  interface IDisposable
  interface IMapSinkRegistry

/// <summary>
/// An adaptive list whose content is supplied by an external snapshot function,
/// re-read only when invalidated via the handle returned by
/// <c>AList.ofExternal</c> (FDA <c>AList.ofExternal</c> parity, MAPA-DESIGN
/// §1.1). The re-read is diffed against the previous snapshot positionally
/// (prefix/suffix, the <c>ChangeableList.ApplyDiff</c> algorithm); the diff is
/// delivered as a <see cref="ListDelta&lt;'T&gt;"/> through the normal delta
/// machinery.
/// </summary>
type ExternalListNode<'T when 'T: equality> =
  new:
    [<InlineIfLambda>] snapshot: (unit -> IReadOnlyList<'T>) ->
      ExternalListNode<'T>

  member Invalidate: unit -> unit
  interface IPostSource
  interface IAdaptiveList<'T>
  interface IDisposable
  interface IListSinkRegistry
