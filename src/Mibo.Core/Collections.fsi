namespace Mibo.Elmish

open System.Collections.Generic

[<AutoOpen>]
module KeyValuePatterns =
  /// Struct-returning `KeyValuePair` active pattern. Unlike FSharp.Core's
  /// `KeyValue`, it does not allocate a reference tuple per enumeration item.
  val inline (|KeyValueV|): kvp: KeyValuePair<'K, 'V> -> struct ('K * 'V)

module Dictionary =
  /// Zero-allocation lookup — avoids the `bool * 'T` reference tuple that
  /// F# allocates for the single-argument `IDictionary.TryGetValue` extension.
  val inline tryGetValue:
    key: 'K -> dictionary: IDictionary<'K, 'V> -> 'V voption

  /// Add-if-absent; returns true when the key was added.
  val inline tryAdd:
    key: 'K -> value: 'V -> dictionary: IDictionary<'K, 'V> -> bool

module ReadOnlyDict =
  val inline tryGetValue:
    key: 'K -> dictionary: IReadOnlyDictionary<'K, 'V> -> 'V voption

module ResizeArray =
  /// Merges two ResizeArrays into one exact-size array: a single allocation
  /// and two memcpy-class copies, with no intermediate arrays or growth.
  val inline mergeToArray: a: ResizeArray<'T> -> b: ResizeArray<'T> -> 'T array
