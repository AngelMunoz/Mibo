namespace Mibo.Adaptive

open System
open System.Collections.Generic
open System.Text.Json
open System.Text.Json.Serialization

/// <summary>
/// System.Text.Json converter for <see cref="ChangeableValue&lt;'T&gt;"/>: the
/// value as a plain JSON scalar. Deserialization rebuilds the node through its
/// constructor, attaching it to the deserializing thread's ambient graph.
/// </summary>
type internal ChangeableValueConverter<'T> =
  internal new: unit -> ChangeableValueConverter<'T>
  inherit JsonConverter<ChangeableValue<'T>>

  override Read:
    reader: byref<Utf8JsonReader> *
    _typeToConvert: Type *
    _options: JsonSerializerOptions ->
      ChangeableValue<'T>

  override Write:
    writer: Utf8JsonWriter *
    value: ChangeableValue<'T> *
    _options: JsonSerializerOptions ->
      unit

/// <summary>
/// System.Text.Json converter for <see cref="ChangeableSet&lt;'T&gt;"/>: the
/// elements as a plain JSON array. See <see cref="ChangeableValueConverter&lt;'T&gt;"/>
/// for the deserialization contract.
/// </summary>
type internal ChangeableSetConverter<'T> =
  internal new: unit -> ChangeableSetConverter<'T>
  inherit JsonConverter<ChangeableSet<'T>>

  override Read:
    reader: byref<Utf8JsonReader> *
    _typeToConvert: Type *
    _options: JsonSerializerOptions ->
      ChangeableSet<'T>

  override Write:
    writer: Utf8JsonWriter *
    value: ChangeableSet<'T> *
    _options: JsonSerializerOptions ->
      unit

/// <summary>
/// System.Text.Json converter for <see cref="ChangeableMap&lt;'K,'V&gt;"/>: the
/// entries as a plain JSON object. See <see cref="ChangeableValueConverter&lt;'T&gt;"/>
/// for the deserialization contract.
/// </summary>
type internal ChangeableMapConverter<'K, 'V when 'K: equality> =
  internal new: unit -> ChangeableMapConverter<'K, 'V>
  inherit JsonConverter<ChangeableMap<'K, 'V>>

  override Read:
    reader: byref<Utf8JsonReader> *
    _typeToConvert: Type *
    _options: JsonSerializerOptions ->
      ChangeableMap<'K, 'V>

  override Write:
    writer: Utf8JsonWriter *
    value: ChangeableMap<'K, 'V> *
    _options: JsonSerializerOptions ->
      unit

/// <summary>
/// System.Text.Json converter for <see cref="ChangeableList&lt;'T&gt;"/>: the
/// elements as a plain JSON array. See <see cref="ChangeableValueConverter&lt;'T&gt;"/>
/// for the deserialization contract.
/// </summary>
type internal ChangeableListConverter<'T> =
  internal new: unit -> ChangeableListConverter<'T>
  inherit JsonConverter<ChangeableList<'T>>

  override Read:
    reader: byref<Utf8JsonReader> *
    _typeToConvert: Type *
    _options: JsonSerializerOptions ->
      ChangeableList<'T>

  override Write:
    writer: Utf8JsonWriter *
    value: ChangeableList<'T> *
    _options: JsonSerializerOptions ->
      unit
