namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open System.Collections.Generic
open System.Runtime.CompilerServices
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish

/// <summary>GPU-identity-free description of a mesh part for the pure merge planner
/// (unit-testable without a GraphicsDevice). The *Id fields are caller-assigned
/// ordinals standing in for identity values (parent-bone world transform, vertex
/// declaration, texture).</summary>
[<Struct>]
type internal MergePartDesc = {
  TransformId: int
  DeclarationId: int
  TextureId: int
  IsSkinned: bool
  VertexCount: int
  IndexCount: int
  SourceNeeds32Bit: bool
}

/// <summary>A merge decision: the source part indices (pipeline iteration order) that
/// can share one draw, and whether the merged index buffer needs 32-bit indices
/// (any 32-bit source, or a combined vertex count past the 16-bit range).</summary>
[<Struct>]
type internal MergeGroup = { PartIndices: int[]; Needs32Bit: bool }

/// <summary>One merged mesh part: the concatenated vertex/index buffers of its
/// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.MergedPart.SourceParts"/>, always
/// drawn with VertexOffset = 0 / StartIndex = 0. <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.MergedPart.SourceParts"/>
/// is retained (in pipeline iteration order) so the forward pass can re-validate
/// per-command material uniformity against the resolved per-part materials.</summary>
[<NoComparison>]
[<Struct>]
type internal MergedPart = {
  VertexBuffer: VertexBuffer
  IndexBuffer: IndexBuffer
  PrimitiveCount: int
  ParentBoneIndex: int
  IsSkinned: bool
  SourceParts: ModelMeshPart[]
}

module internal MergedModelParts =
  /// <summary>Pure merge planner: groups part indices that share
  /// (parent-bone world transform, vertex declaration, texture, skinned flag) into
  /// mergeable groups. Only groups with more than one member are returned, in stable
  /// first-appearance order; a model whose parts all differ returns an empty array
  /// (zero overhead).</summary>
  val planMerge: parts: MergePartDesc array -> MergeGroup array
  /// <summary>Builds the merged geometry for <paramref name="model"/>, or null when no
  /// parts merge (cached by <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.MergedModelParts.tryGet"/>).
  /// Vertex data is copied per part slice (<c>VertexOffset * stride</c>, <c>NumVertices * stride</c>)
  /// into one static vertex buffer per group; indices are rebased by the accumulated
  /// vertex offset and widened to 32-bit when the group needs it.</summary>
  val build: gd: GraphicsDevice * model: Model -> MergedPart array
  /// <summary>The cached merged parts for <paramref name="model"/>, built on first use
  /// by whichever pass (shadow or forward) sees the model first. <c>ValueNone</c> means
  /// no parts merge — callers draw per original part, today's behavior.</summary>
  val tryGet: gd: GraphicsDevice * model: Model -> MergedPart array voption

/// <summary>Per-part vertex-stream rebuild for semantically-colliding models.
///
/// The instance vertex stream declares its world-matrix rows and palette offset
/// on TextureCoordinate usage indices 1..6; MonoGame's input-layout builders
/// match shader inputs to the first bound stream carrying the semantic (DX12)
/// or renumber duplicates (DirectX), so a mesh whose vertices carry extra UV
/// channels on those indices silently steals or shifts the instance stream's
/// semantics and corrupts every instance transform (see
/// <c>SkinnedInstanceSemantics</c>).
///
/// The fix keeps real batching: this module rebuilds a colliding part's vertex
/// buffer ONCE — copying only the elements the instanced shaders read
/// (position, texcoord 0, normal, blend indices/weights, everything
/// non-colliding) into a compacted declaration, slicing the part's own
/// vertices, and rebasing its index slice. Draw sites consume the cached
/// (vb, ib, vertexOffset, startIndex) tuple exactly like a merged part; the
/// extra channels were never read by any instanced technique, so output is
/// bit-identical. Lifetime mirrors <c>MergedModelParts</c>: GPU buffers die
/// with the part/Model, the weak table keeps them collectible.</summary>
module internal InstancedPartStreams =
  /// Reference wrapper — ConditionalWeakTable values must be reference types.
  [<Sealed>]
  type private Streams =
    private new:
      vb: VertexBuffer * ib: IndexBuffer * vOff: int * sIdx: int -> Streams

    member private Vb: VertexBuffer
    member private Ib: IndexBuffer
    member private VOff: int
    member private SIdx: int

  /// <summary>The streams to draw <paramref name="part"/> with on a two-stream
  /// instanced draw: the original buffers when the declaration doesn't collide,
  /// otherwise a rebuilt (vb, ib, 0, 0) slice. Cached per part.</summary>
  val resolve:
    gd: GraphicsDevice * part: ModelMeshPart ->
      struct (VertexBuffer * IndexBuffer * int * int)
