namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics3D

/// <summary>Constants for the skinned-instanced bone-palette texture.</summary>
module internal PaletteTexture =
  /// <summary>Max palette-texture height (instances per chunk). Well under every
  /// backend's max texture height; draws with more instances are split into chunks.</summary>
  [<Literal>]
  val MaxHeight: int = 2048

  /// <summary>Texture/sampler slot the palette texture is declared on in
  /// <c>ForwardPbr.fx</c> and <c>DepthShadow.fx</c> (<c>register(t6)</c>/<c>register(s6)</c>).</summary>
  [<Literal>]
  val SamplerSlot: int = 6

  /// <summary>
  /// Copies <paramref name="count"/> matrices from <paramref name="palettes"/> (starting at
  /// <paramref name="startIndex"/>) into <paramref name="staging"/> as 4 row-major Vector4
  /// texels each, growing it on demand, and returns the array to hand to
  /// <c>SetData&lt;Vector4&gt;</c> (with <c>count * 4</c> elements).
  /// </summary>
  /// <remarks>
  /// MonoGame rejects <c>SetData&lt;Matrix&gt;</c> on a <c>SurfaceFormat.Vector4</c> texture
  /// (<c>Matrix</c> is larger than the texel), so the upload goes through texel-sized
  /// <see cref="T:Microsoft.Xna.Framework.Vector4"/>s — 4 consecutive row texels per matrix,
  /// matching the shaders' <c>float4x4(r0..r3)</c> reconstruction. <c>Matrix</c> and
  /// <c>Vector4</c> are layout-compatible (16 / 4 contiguous sequential floats), so the
  /// "conversion" is a single <see cref="T:System.Runtime.InteropServices.MemoryMarshal"/>
  /// span copy (one memmove), not per-element field reads.
  /// </remarks>
  val stage:
    staging: Vector4 array ->
    palettes: Matrix array ->
    startIndex: int ->
    count: int ->
      Vector4 array

/// <summary>Constants for the grouped-uniform skinned-instanced path (the DX12
/// fallback — ForwardPbr.fx SkinnedInstancedGrouped / DepthShadow.fx
/// DepthSkinnedInstancedGrouped).</summary>
module internal PaletteGroup =
  /// <summary>Bone matrices per group for the FORWARD grouped effect — the shader's
  /// <c>bonePaletteGroup[448]</c>. mgfx packs ALL of an effect's globals into one shared
  /// <c>$Globals</c> constant buffer whose size is stored as a signed Int16 (32767 cap —
  /// Effect.cs ReadEffect reads it as Int16). Measured non-palette $Globals cost
  /// (cb-size probe, 2026-08-01): ForwardPbrGrouped 3156B, so 448×64+3156 = 31828B —
  /// under the cap with headroom for small shader edits. A named cbuffer at register(b1)
  /// was tried and rejected: the MonoGame native DX12 backend only wires b0 ($Globals).
  /// Instances per group are <c>maxMatrices / boneCount</c>; draws with more instances
  /// are split into groups.</summary>
  [<Literal>]
  val MaxMatrices: int = 448

  /// <summary>Bone matrices per group for the DEPTH grouped effect — the shader's
  /// <c>bonePaletteGroup[500]</c>. The depth effect's non-palette $Globals cost is only
  /// 128B (matModel + viewProj), so 500×64+128 = 32128B fits the Int16
  /// cap. Larger depth groups mean fewer shadow-pass draws per frame.</summary>
  [<Literal>]
  val MaxMatricesDepth: int = 500

  /// <summary>Instances per group for boneCount; 0 when boneCount exceeds
  /// maxMatrices (the caller must fall back to per-instance draws).</summary>
  val groupSizeFor: maxMatrices: int -> boneCount: int -> int

  /// <summary>Number of groups for instanceCount at boneCount; 0 when boneCount
  /// exceeds maxMatrices.</summary>
  val groupCountFor:
    maxMatrices: int -> instanceCount: int -> boneCount: int -> int

  /// <summary>Fill scratch with (start, count, null-texture) group descriptors
  /// for the DX12 grouped-uniform skinned-instanced path; returns the group
  /// count, or -1 when boneCount exceeds maxMatrices (scratch contents are then
  /// undefined). scratch must hold at least groupCountFor entries.</summary>
  val planGroups:
    maxMatrices: int ->
    instanceCount: int ->
    boneCount: int ->
    scratch: struct (int * int * Texture2D) array ->
      int

/// <summary>Semantic-collision detection for the skinned + instanced two-stream
/// draws. The instance vertex stream carries the per-instance world rows and
/// palette offset on TextureCoordinate usage indices 1..6 (5 = instance color).
/// MonoGame's input-layout builders match each shader input to the first bound
/// stream that carries the semantic (DX12 native) or renumber duplicates
/// (DirectX), so a mesh whose vertices carry extra UV channels —
/// TextureCoordinate 1..6, e.g. the Kenney platformer-kit characters' texture
/// ID channel — silently steals or shifts the instance stream's semantics and
/// corrupts every instance transform. Colliding parts are rebuilt once via
/// <c>InstancedPartStreams</c> (colliding channels dropped) so they still
/// batch; TextureCoordinate 0 never collides.
///
/// The per-model answer is cached: <c>GetVertexElements</c> clones its array
/// per call and the call sites run per frame, so the scan must not repeat.</summary>
module internal SkinnedInstanceSemantics =
  /// True when <paramref name="elements"/> contain a TextureCoordinate element
  /// on usage index 1..6. Pure — no graphics device needed, unit-testable.</summary>
  val elementsCollide: elements: VertexElement array -> bool
  /// True when <paramref name="part"/>'s vertex declaration carries a
  /// TextureCoordinate element on usage index 1..6.
  val partCollides: part: ModelMeshPart -> bool

  [<Sealed>]
  type private Collision =
    private new: value: bool -> Collision
    member private Value: bool

  /// True when any mesh part of <paramref name="model"/> collides (see
  /// <see cref="M:partCollides"/>). Instance rows ride TEXCOORD1..4 (+5/6), so
  /// a second UV channel anywhere in the model corrupts the composed streams.
  /// Cached per model for the model's lifetime — the scan allocates and the
  /// call sites are per frame.</summary>
  val modelCollides: model: Model -> bool

/// <summary>
/// Pools <see cref="T:Microsoft.Xna.Framework.Graphics.Texture2D"/> bone-palette textures
/// (<see cref="F:Microsoft.Xna.Framework.Graphics.SurfaceFormat.Vector4"/>) keyed by
/// (width, height). Acquired textures stay checked out until
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexturePool.ReleaseAll"/> — called once
/// per frame, mirroring <see cref="T:Mibo.Elmish.Graphics3D.RenderTargetPool3D"/>'s lifetime.
/// </summary>
/// <remarks>
/// The per-frame lifetime is a correctness requirement, not just an allocation optimization:
/// palette textures are re-uploaded via <c>SetData</c> once per chunk within a single frame,
/// and on the native DX12 backend uploads execute immediately while draws execute at end of
/// frame — reusing one texture across chunks would make every draw read the LAST chunk's
/// palettes (the same hazard <c>DynamicVertexBuffer</c> solves for instance vertex buffers).
/// A fresh-from-pool texture per chunk keeps each draw's palette data intact.
/// </remarks>
type PaletteTexturePool =
  new: ?maxIdlePerSize: int -> PaletteTexturePool
  /// <summary>Acquires a palette texture of the given size, reusing a released one when
  /// available. The texture stays checked out until the next <c>ReleaseAll</c>.</summary>
  member Acquire: gd: GraphicsDevice * width: int * height: int -> Texture2D
  /// <summary>Returns all checked-out textures to the pool. Call once per frame, before the
  /// frame's first skinned-instanced draw (the previous frame's draws were already submitted).
  /// Idle textures kept per size track this frame's demand (floor: the cap); extras are
  /// disposed.</summary>
  member ReleaseAll: unit -> unit
  interface System.IDisposable

/// <summary>
/// Per-frame cache of staged bone-palette texture chunks for skinned + instanced draws,
/// SHARED by the shadow pass and the forward PBR pass: both passes stage the same palettes
/// every frame, so doing it in each pass doubled the most expensive per-frame work
/// (<c>count * boneCount</c> matrices at 64B each, staged + uploaded). The first pass to
/// request a (palettes, boneCount, count) triple stages + uploads it; the second gets the
/// same chunk textures back.
/// </summary>
/// <remarks>
/// Memo validity is per frame: the palettes arrays are game-owned and stable for the
/// duration of the frame's render flush (both passes draw from the same command buffer
/// before the game mutates them again), and <c>ReleaseAll</c> — called once per frame
/// alongside the pool's — drops every memo. Keyed by array reference + (boneCount, count).
/// </remarks>
type PaletteChunkCache =
  new: unit -> PaletteChunkCache

  /// <summary>Returns the palette-texture chunks covering <paramref name="count"/>
  /// instances (≤ <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexture.MaxHeight"/>
  /// instances per chunk) as (chunkStart, chunkCount, texture) triples, staging +
  /// uploading them on first request this frame.</summary>
  member Obtain:
    gd: GraphicsDevice * palettes: Matrix array * boneCount: int * count: int ->
      struct (int * int * Texture2D) array

  /// <summary>Returns last frame's chunk textures to the pool and drops every memo
  /// (per-frame lifetime — see <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexturePool"/>).</summary>
  member ReleaseAll: unit -> unit
  interface System.IDisposable

/// <summary>
/// Per-frame cache of staged per-instance world rows (<c>VertexInstanceWorldPalette</c>:
/// world matrix + chunk-local palette row) for skinned + instanced draws, SHARED by the
/// shadow pass and the forward PBR pass on the palette-texture backends (DX11/Vulkan).
/// Both passes stage the same rows every frame — the chunk plan is already shared via
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/>, so chunk-local
/// offsets match and one staging pass can serve both passes' vertex-buffer uploads
/// (each pass still uploads into its OWN DynamicVertexBuffer — the two passes never
/// share a buffer, preserving the no-race DX12 upload-ordering design).
/// </summary>
/// <remarks>
/// Memo validity is per frame, same as <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/>:
/// the buffer copies caller transforms into per-frame rented arrays at record time, so each
/// command's array is stable for the duration of the render flush, and
/// <c>ReleaseAll</c> — called once per frame alongside the palette cache's — drops every
/// memo. Keyed by array reference + count. The DX12 grouped path does NOT use this cache:
/// its forward/depth group budgets differ (PaletteGroup.MaxMatrices vs MaxMatricesDepth),
/// so chunk-local offsets differ per pass and staging stays per pass there.
/// </remarks>
type InstanceWorldCache =
  new: unit -> InstanceWorldCache

  /// <summary>Returns the staged rows covering <paramref name="count"/> instances under
  /// the given chunk plan ((chunkStart, chunkCount, _) triples), staging them on first
  /// request this frame. Row j of a chunk carries PaletteOffset j — chunk-local, matching
  /// the palette texture that holds only that chunk.</summary>
  member Obtain:
    transforms: Matrix array *
    count: int *
    chunks: struct (int * int * 'T) array *
    chunkTotal: int ->
      VertexInstanceWorldPalette array

  /// <summary>Drops every memo (per-frame lifetime); pool arrays are kept (grow-only).</summary>
  member ReleaseAll: unit -> unit
