namespace Mibo.Elmish

open System
open System.Collections.Generic

/// <summary>A function that dispatches messages to the Elmish update loop.</summary>
type Dispatch<'Msg> = 'Msg -> unit
/// <summary>
/// A function that sets up a subscription and returns a disposable for cleanup.
/// </summary>
/// <remarks>
/// When the runtime calls this, it passes the dispatch function. The returned
/// <see cref="T:System.IDisposable"/> will be called when the subscription is no longer needed.
/// </remarks>
type Subscribe<'Msg> = Dispatch<'Msg> -> IDisposable

/// <summary>
/// Represents a subscription that listens for external events and dispatches messages.
/// </summary>
/// <remarks>
/// Subscriptions are the Elmish way to handle external event sources (input devices,
/// timers, network events). The runtime diffs subscriptions by SubId to determine
/// which to start/stop across frames.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Sub<'Msg> =
  /// No subscription (use <see cref="M:Mibo.Elmish.Sub.none"/>)
  | NoSub
  /// An active subscription with a unique ID
  | Active of SubId * Subscribe<'Msg>
  /// Multiple subscriptions combined
  | BatchSub of Sub<'Msg>[]

/// <summary>
/// Functions for creating and composing Elmish subscriptions.
/// </summary>
/// <remarks>
/// Subscriptions connect external event sources to the Elmish update loop.
/// The runtime automatically manages subscription lifecycle based on SubId diffing.
/// </remarks>
module Sub =
  /// <summary>An empty subscription that does nothing. Use when no subscriptions are needed.</summary>
  val none: Sub<'a>
  /// <summary>
  /// Combines multiple subscriptions into a single subscription.
  /// </summary>
  /// <remarks>
  /// Subscriptions are merged efficiently and duplicates are not filtered.
  /// Use unique SubIds to ensure proper subscription diffing.
  /// </remarks>
  val batch: subs: Sub<'Msg> seq -> Sub<'Msg>
  val inline batch2: a: Sub<'Msg> * b: Sub<'Msg> -> Sub<'Msg>
  val inline batch3: a: Sub<'Msg> * b: Sub<'Msg> * c: Sub<'Msg> -> Sub<'Msg>

  val inline batch4:
    a: Sub<'Msg> * b: Sub<'Msg> * c: Sub<'Msg> * d: Sub<'Msg> -> Sub<'Msg>

  [<TailCall>]
  val internal flatten:
    stack: ResizeArray<Sub<'Msg>> ->
    results: ResizeArray<struct (SubId * Subscribe<'Msg>)> ->
      unit

  [<NoComparison>]
  [<Struct>]
  type private MapWork<'A> =
    | Visit of sub: Sub<'A>
    | BuildBatch of len: int

  /// <summary>
  /// Maps a subscription producing messages of type 'A to produce messages of type 'Msg.
  /// </summary>
  /// <remarks>
  /// This is essential for parent-child composition where child modules have
  /// their own message types. The idPrefix is prepended to all subscription IDs
  /// to namespace them properly.
  /// </remarks>
  /// <example>
  /// <code>
  /// // In parent module:
  /// let childSub = Child.subscribe ctx |> Sub.map "child" ChildMsg
  /// </code>
  /// </example>
  val map: idPrefix: string -> f: ('A -> 'Msg) -> sub: Sub<'A> -> Sub<'Msg>
