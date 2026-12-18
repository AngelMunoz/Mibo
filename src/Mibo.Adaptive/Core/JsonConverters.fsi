namespace Mibo.Adaptive

open System
open System.Text.Json
open System.Text.Json.Serialization

/// <summary>
/// The System.Text.Json entry point for changeable nodes. The four changeable
/// node types (<c>cval</c>, <c>cset</c>, <c>cmap</c>, <c>clist</c>) carry a
/// <c>JsonConverter</c> attribute pointing here, so a plain
/// <c>JsonSerializer.Serialize</c> / <c>JsonSerializer.Deserialize</c> call
/// round-trips a node with no options and no converter registration.
/// </summary>
/// <remarks>
/// The wire format is the bare payload: cval -&gt; scalar, cset/clist -&gt; array,
/// cmap -&gt; object. Deserialization rebuilds the node through its constructor,
/// so the node attaches to the deserializing thread's ambient graph and all
/// transient machinery (sinks, journal, post ring, scratch buffers) starts
/// fresh. The version counter is not persisted.
/// </remarks>
/// <example>
/// <code>
/// let v = CVal.create 10
/// let json = JsonSerializer.Serialize v
/// let v' = JsonSerializer.Deserialize&lt;cval&lt;int&gt;&gt; json
/// </code>
/// </example>
type ChangeableConverterFactory =
  new: unit -> ChangeableConverterFactory
  inherit JsonConverterFactory
  override CanConvert: typeToConvert: Type -> bool

  override CreateConverter:
    typeToConvert: Type * _options: JsonSerializerOptions -> JsonConverter
