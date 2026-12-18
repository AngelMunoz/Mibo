namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities
open Mibo.Elmish
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D

/// <summary>A mesh draw collected for the shadow pass (caster geometry).</summary>
[<NoComparison>]
[<Struct>]
type ShadowMeshDraw = {
  Mesh: PrimitiveMesh
  /// <summary>First vertex of the mesh's slice within its shared buffer (baseVertex).</summary>
  VertexOffset: int
  /// <summary>First index of the mesh's slice within its shared buffer (startIndex).</summary>
  StartIndex: int
  Transform: Matrix
  /// World-space bounds (mesh.Bounds transformed by Transform). Precomputed at collection
  /// time so the per-caster frustum cull in runShadowPass is a single ContainmentType check.
  WorldBounds: BoundingSphere
  /// Whether this draw was emitted while shadows were enabled. The shadow pass renders only
  /// draws with <c>CastsShadow = true</c>; the scene-depth pass renders all of them.
  CastsShadow: bool
}

/// <summary>A skinned caster draw collected for the shadow pass (B12).</summary>
/// <remarks>
/// Unlike <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowMeshDraw"/>, a skinned caster
/// carries no world-space bounds: a bare <c>ModelMeshPart</c> has no parent reference, so the
/// part's <c>ModelMesh.BoundingSphere</c> isn't reachable at collection time. Skinned casters
/// are therefore drawn unconditionally (no per-light frustum cull) — correct for the sample's
/// single animated character; the per-caster cull only matters at scale for instanced terrain.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowSkinnedDraw = {
  Part: ModelMeshPart
  Transform: Matrix
  Bones: Matrix[]
  /// Whether this draw was emitted while shadows were enabled (see ShadowMeshDraw).
  CastsShadow: bool
}

/// <summary>A static <c>ModelMeshPart</c> caster collected for the shadow pass.</summary>
/// <remarks>
/// Like <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowSkinnedDraw"/>, this carries no
/// world-space bounds: a bare <c>ModelMeshPart</c> has no parent reference, so the part's
/// <c>ModelMesh.BoundingSphere</c> isn't reachable at collection time. Static-model casters are
/// therefore drawn unconditionally (no per-light frustum cull) — correct for typical scene sizes.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowModelPartDraw = {
  Part: ModelMeshPart
  Transform: Matrix
  /// Whether this draw was emitted while shadows were enabled (see ShadowMeshDraw).
  CastsShadow: bool
}

/// <summary>An instanced caster draw collected for the shadow pass.</summary>
/// <remarks>
/// Instanced geometry (e.g. a game world's block grid rendered via <c>DrawInstanced</c>) MUST
/// cast shadows. Unlike <c>ShadowMeshDraw</c> this carries many per-instance world transforms;
/// the pass renders it via the depth effect's <c>DepthInstanced</c> technique with a two-stream
/// vertex bind (mesh + per-instance <c>VertexInstanceWorld</c>), one <c>DrawInstancedPrimitives</c>
/// per light. No per-instance frustum cull — the sample already chunk-culls the source commands,
/// so the emitted count is small; the cost is bounded by the surviving instance counts.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowInstancedDraw = {
  Mesh: PrimitiveMesh
  /// <summary>First vertex of the mesh's slice within its shared buffer (baseVertex).</summary>
  VertexOffset: int
  /// <summary>First index of the mesh's slice within its shared buffer (startIndex).</summary>
  StartIndex: int
  Transforms: Matrix[]
  /// The command's per-instance tint colors — read by the instance filter (null when
  /// the command drew uncolored; nothing to filter then).
  Colors: Color[] voption
  /// Which instances cast: the transparent tint instances defer to the sorted
  /// transparent pass in the forward pipeline, so depth renders the opaque half only.
  Filter: Opacity.InstanceOpacityFilter
  InstanceCount: int
  /// Whether this draw was emitted while shadows were enabled (see ShadowMeshDraw).
  CastsShadow: bool
}

/// <summary>A skinned + instanced caster draw collected for the shadow pass.</summary>
/// <remarks>
/// One entry per skinned <c>ModelMeshPart</c> of a <c>DrawAnimatedModelInstanced</c> command —
/// or one per MERGED part group when the model has mergeable skinned parts (off-GL;
/// depth binds no material state, so merged geometry is always valid here). Shares
/// the command's per-instance transforms + flat bone palettes
/// (<c>InstanceCount * boneCount</c>, instance-major). Rendered via the depth effect's
/// <c>DepthSkinnedInstanced</c> technique (palette texture + two-stream bind); on the OpenGL
/// backend (no vertex texture fetch) the pass falls back to per-instance <c>DepthSkinned</c>
/// draws. Colors/material overrides are irrelevant to depth and not carried. Like the other
/// part-based casters, no world-space bounds — drawn unconditionally.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowSkinnedInstancedDraw = {
  /// The original part — used ONLY by the OpenGL per-instance fallback (drawPart needs
  /// its Effect). Null for merged entries, which that path never produces.
  Part: ModelMeshPart
  /// Draw geometry: the original part's buffers (VertexOffset/StartIndex/PrimitiveCount
  /// of the part) or the merged group's buffers (offsets 0) — see
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.MergedModelParts.tryGet"/>.
  VertexBuffer: VertexBuffer
  IndexBuffer: IndexBuffer
  VertexOffset: int
  StartIndex: int
  PrimitiveCount: int
  Transforms: Matrix[]
  Palettes: Matrix[]
  /// The command's per-instance tint colors — read by the instance filter (null when
  /// the command drew uncolored; nothing to filter then).
  Colors: Color[] voption
  /// Which instances of this entry cast: the transparent tint instances defer to the
  /// sorted transparent pass in the forward pipeline, so depth renders the opaque
  /// half only.
  Filter: Opacity.InstanceOpacityFilter
  InstanceCount: int
  BoneCount: int
  /// Whether this draw was emitted while shadows were enabled (see ShadowMeshDraw).
  CastsShadow: bool
}

/// <summary>
/// Cached <see cref="T:Microsoft.Xna.Framework.Graphics.EffectParameter"/> handles for the
/// depth-only shadow pass effect (<c>DepthShadow.fx</c>).
/// </summary>
[<NoComparison>]
[<Struct>]
type ShadowEffectParams = {
  MatModel: EffectParameter
  ViewProj: EffectParameter
  // Skinning (B12 DepthSkinned technique): bone palette. null on the plain Depth technique —
  // the skinned-caster path uploads only when present.
  Bones: EffectParameter
  // Skinned + instanced (DepthSkinnedInstanced technique): the RGBA32F bone-palette
  // texture + its texel dimensions. null on the OpenGL effect (the technique is
  // compiled out there) — the null-safe setters no-op.
  PaletteTex: EffectParameter
  PaletteTexSize: EffectParameter
  // Grouped-uniform skinned + instanced (DepthSkinnedInstancedGrouped technique — the
  // DX12 fallback): one group of bone palettes as a constant array. The bone stride
  // arrives pre-multiplied in the instance PaletteOffset (a groupBoneCount uniform
  // does not survive DX12 mgfx reflection). null on the OpenGL effect; unused on
  // DX11/Vulkan.
  BonePaletteGroup: EffectParameter
}

/// <summary>
/// Owns the shadow atlas + depth effect + pooled scratch the shadow pass needs, reused across
/// frames. Constructed once by the pipeline; <c>EnsureResources</c> allocates the GPU atlas lazily
/// against the real device on the first shadow pass.
/// </summary>
type ShadowResources =
  new:
    atlasCfg: ShadowAtlasConfig * biasCfg: ShadowBiasConfig -> ShadowResources

  /// <summary>The shadow atlas (owns the R32F RenderTarget2D, allocated lazily).</summary>
  member Atlas: ShadowAtlas
  /// <summary>The depth-only effect (DepthShadow.fx), loaded lazily on first shadow pass.</summary>
  member Effect: Effect voption with get, set
  /// <summary>Cached depth-effect parameter handles (built when the effect loads).</summary>
  member Params: ShadowEffectParams voption with get, set
  /// <summary>The isolated grouped-uniform depth effect (DepthShadowGrouped.fx), loaded lazily
  /// on DX12 only. On DX12 the main DepthShadow.fx's bonePaletteGroup params are dropped by
  /// mgfx reflection; this isolated effect carries them.</summary>
  member GroupedEffect: Effect voption with get, set
  /// <summary>Cached grouped depth-effect parameter handles (built when the grouped effect loads).</summary>
  member GroupedParams: ShadowEffectParams voption with get, set
  /// <summary>The frame's shadow-origin override (SetShadowOrigin); ValueNone = use the atlas strategy.</summary>
  member Origin: Vector3 voption with get, set
  /// <summary>
  /// Cached RasterizerState (polygon-offset bias + back-face culling). Created once on first
  /// shadow pass; disposed by the pipeline. Avoids per-frame GPU-state allocation.
  /// </summary>
  member Raster: RasterizerState with get, set
  /// <summary>Pooled caster mesh draws collected from the buffer (gated by EnableShadows/DisableShadows).</summary>
  member Draws: ShadowMeshDraw array with get, set
  /// <summary>Pooled skinned-caster draws (B12). Grows on demand.</summary>
  member SkinnedDraws: ShadowSkinnedDraw array with get, set
  /// <summary>Pooled static-ModelMeshPart caster draws (DrawModel/DrawModelWith). Grows on demand.</summary>
  member ModelPartDraws: ShadowModelPartDraw array with get, set
  /// <summary>Pooled instanced-caster draws (the world's block grid etc.). Grows on demand.</summary>
  member InstancedDraws: ShadowInstancedDraw array with get, set
  /// <summary>Pooled skinned + instanced caster draws (DrawAnimatedModelInstanced). Grows on demand.</summary>
  member SkinnedInstancedDraws: ShadowSkinnedInstancedDraw array with get, set
  /// <summary>Scratch: original parts covered by a merged group during skinned +
  /// instanced caster collection; cleared per command.</summary>
  member MergedCovered: Collections.Generic.HashSet<ModelMeshPart> with get
  /// <summary>CPU staging array for the per-instance <c>VertexInstanceWorldPalette</c> rows of
  /// skinned + instanced casters — DX12 only (the grouped path stages per pass there because the
  /// forward/depth group budgets differ). DX11/Vulkan stage through the shared InstanceWorldCache
  /// instead. Grows to the largest chunk seen. Reused across frames.</summary>
  member SkinnedInstancedStaging: VertexInstanceWorldPalette array with get, set
  /// <summary>Growable per-instance vertex buffer for skinned + instanced shadow casters. Owned
  /// by the shadow pass (not shared with the forward-pass PBR buffers) so the two passes never
  /// race on it. Disposed at shutdown; recreated when a chunk exceeds the current capacity.</summary>
  member SkinnedInstancedVertexBuffer: VertexBuffer voption with get, set
  /// <summary>Cached 2-slot binding array for SetVertexBuffers on the instanced paths
  /// (avoids the params-array allocation per call — thousands per frame on DX12).
  /// Contents are rewritten per call and consumed immediately.</summary>
  member InstanceBindings: VertexBufferBinding array with get
  /// <summary>Shared per-frame palette-chunk cache for skinned + instanced casters (aliased
  /// with the forward pass by ForwardPipeline so each frame's palettes are staged + uploaded
  /// once, not per pass — see <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/>).</summary>
  member PaletteChunks: PaletteChunkCache with get, set
  /// <summary>Shared per-frame instance-world staging cache for skinned + instanced casters
  /// (aliased with the forward pass by ForwardPipeline — DX11/Vulkan only, see
  /// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.InstanceWorldCache"/>).</summary>
  member InstanceWorlds: InstanceWorldCache with get, set
  /// <summary>Pooled bone-palette scratch for the grouped-uniform skinned + instanced depth
  /// path (the DX12 fallback — DepthSkinnedInstancedGrouped). Sized to
  /// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.PaletteGroup.MaxMatricesDepth"/>; grown on demand.</summary>
  member GroupPaletteScratch: Matrix array with get, set
  /// <summary>Pooled DX12 group descriptors ((start, count, null-texture) triples)
  /// for the grouped-uniform skinned + instanced depth path; grown on demand — see
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteGroup.planGroups"/>.</summary>
  member GroupChunkScratch: struct (int * int * Texture2D) array with get, set
  /// <summary>CPU staging array for the per-instance <c>VertexInstanceWorld</c> rows. Grows to the
  /// largest instanceCount seen across collected instanced casters. Reused across frames.</summary>
  member InstanceStaging: VertexInstanceWorld array with get, set
  /// <summary>Growable per-instance vertex buffer for instanced shadow casters. Owned by the shadow
  /// pass (not shared with the forward-pass PBR instance VB) so the two passes never race on it.
  /// Disposed at shutdown; recreated when an instanced caster exceeds the current capacity.</summary>
  member InstanceVertexBuffer: VertexBuffer voption with get, set
  /// <summary>Per-light shadow slot mapping, indexed by lights.PointLights/SpotLights position; -1 = no shadow.</summary>
  member PointShadowSlots: int array with get, set
  /// <summary>Per-light shadow slot mapping for spot lights; -1 = no shadow.</summary>
  member SpotShadowSlots: int array with get, set
  /// <summary>Grow-only scratch for save/restore of the caller's render-target bindings around
  /// a shadow/depth pass — avoids a <c>GetRenderTargets()</c> array allocation per pass.
  /// Resized only when the bound count changes; used sequentially (atlas pass, then depth
  /// pre-pass), never re-entrantly.</summary>
  member RenderTargetScratch: RenderTargetBinding array with get, set
  /// <summary>Pooled scratch for the multi-caster shadowViewProjs upload.</summary>
  member ViewProjsScratch: Matrix array with get, set
  /// <summary>Pooled scratch for the per-caster <c>shadowBiases</c> upload (receiver-side
  /// depth bias). Copied from <c>Atlas.Biases</c> each frame.</summary>
  member BiasesScratch: float32 array with get, set
  /// <summary>Pooled scratch for the multi-caster shadowUVOffsets upload.</summary>
  member UVOffsetsScratch: Vector4 array with get, set
  /// <summary>Reused per-caster frustum (updated in-place via .Matrix) to avoid per-frame allocation.</summary>
  member Frustum: BoundingFrustum
  /// <summary>Pooled bone-palette staging array for skinned casters (B12). Shader's MAX_BONES is 128.</summary>
  member BonePaletteScratch: Matrix array with get, set
  /// <summary>The last frame's shadow pass output — read by the forward pass (Shade overrides +
  /// user-effect scopes) so a custom shader can opt into shadow sampling. ValueNone when no
  /// shadow-casting light exists or DepthShadow.fx is unavailable.</summary>
  member ShadowResult: ShadowResult voption with get, set
  /// <summary>Opaque-geometry counts from the last unified collection. Populated whenever the
  /// shadow pass or a scene-depth pass collected geometry. The scene-depth render reads the same
  /// collected arrays (all entries), while the shadow render reads only <c>CastsShadow</c> entries.</summary>
  member CollectedDrawCount: int with get, set
  member CollectedSkinnedCount: int with get, set
  member CollectedModelPartCount: int with get, set
  member CollectedInstancedCount: int with get, set
  member CollectedSkinnedInstancedCount: int with get, set
  /// <summary>Running <c>EnableShadows</c>/<c>DisableShadows</c> state while a collection
  /// walk is in progress (set by <c>ShadowPass.beginCollect</c>, read by
  /// <c>ShadowPass.collectCommand</c>). Outside a collection walk its value is stale.</summary>
  member CollectCastEnabled: bool with get, set

/// <summary>The extracted shadow pass: caster geometry types, per-light ViewProj builders, and the pass body.</summary>
module internal ShadowPass =
  /// <summary>Builds the shadow-pass parameter handles once after load.</summary>
  val buildShadowParams: e: Effect -> ShadowEffectParams

  /// <summary>
  /// Builds the directional light's orthographic shadow ViewProj with texel-space snapping.
  /// World-space origin snapping alone leaves sub-texel crawl as the camera or sun moves; this
  /// rounds the light clip-space projection to whole atlas texels so shadow-map pixels stay
  /// locked to world geometry and the shadow stops rotating/sliding.
  /// </summary>
  val buildDirectionalViewProj:
    atlasCfg: ShadowAtlasConfig ->
    shadowOrigin: Vector3 voption ->
    lightDir: Vector3 ->
    activeCamera: Camera3D ->
      Matrix

  /// <summary>
  /// Builds a point light's shadow ViewProj — a single-face 90° perspective frustum
  /// covering the given shadow direction. Used by the forward shader for point-light shadows.
  /// </summary>
  val buildPointViewProj:
    lightPos: Vector3 * shadowDir: Vector3 * lightRadius: float32 -> Matrix

  /// <summary>
  /// Builds a spot light's shadow ViewProj — a perspective frustum from the light position toward
  /// <c>pos + dir</c>, with FOV from the outer cutoff cone. §6.1 application order.
  /// </summary>
  val buildSpotViewProj: light: SpotLight3D -> Matrix
  val drawPart: gd: GraphicsDevice * part: ModelMeshPart -> unit
  /// <summary>
  /// Starts a geometry-collection walk: resets the collected counts and the running
  /// <c>EnableShadows</c>/<c>DisableShadows</c> state on <paramref name="res"/>. Pair with
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.collectCommand"/> per command —
  /// either driven by <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.collectGeometry"/>
  /// over a buffer slice, or inline in the forward pipeline's pre-scan (single-camera frames,
  /// so the frame's buffer is walked twice instead of three times).
  /// </summary>
  val beginCollect: res: ShadowResources -> initialCastEnabled: bool -> unit

  /// <summary>
  /// Collects one buffer command into the pooled arrays on <paramref name="res"/>, recording a
  /// <c>CastsShadow</c> flag per entry (snapshot of the running cast state — see
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.beginCollect"/>). Shared by the
  /// shadow render (filters to <c>CastsShadow = true</c>) and the scene-depth render (all
  /// entries). Transparent geometry is never collected — the depth pass is binary (no alpha
  /// test), so a transparent caster would occlude at full strength; being shared, the
  /// exclusion also applies to the scene-depth render. <paramref name="gd"/> is used only to
  /// lazily build merged part groups for skinned + instanced models
  /// (<see cref="M:Mibo.Elmish.Graphics3D.Pipelines.MergedModelParts.tryGet"/>).
  /// </summary>
  val collectCommand:
    gd: GraphicsDevice -> res: ShadowResources -> cmd: Command3D -> unit

  /// <summary>
  /// Scans the buffer range <c>[startIdx, endIdx)</c> and collects every opaque draw into the
  /// pooled arrays on <paramref name="res"/>, recording a <c>CastsShadow</c> flag per entry
  /// (snapshot of the <c>EnableShadows</c>/<c>DisableShadows</c> state when the draw was emitted,
  /// starting from <paramref name="initialCastEnabled"/>). Shared by the shadow render (filters
  /// to <c>CastsShadow = true</c>) and the scene-depth render (all entries), so shadow + depth
  /// never re-scan the buffer. Stashes the counts on <paramref name="res"/>. Thin slice
  /// wrapper over <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.beginCollect"/> +
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.collectCommand"/> — single-camera
  /// frames collect inline in the forward pipeline's pre-scan instead.
  /// </summary>
  val collectGeometry:
    gd: GraphicsDevice ->
    buffer: RenderBuffer3D ->
    startIdx: int ->
    endIdx: int ->
    initialCastEnabled: bool ->
    res: ShadowResources ->
      unit

  val renderPrimitiveSpan:
    gd: GraphicsDevice ->
    effect: Effect ->
    shadowParams: ShadowEffectParams ->
    viewProj: Matrix ->
    draws: ShadowMeshDraw array ->
    count: int ->
    shouldRender: (int -> bool) ->
      unit

  val renderModelPartSpan:
    gd: GraphicsDevice ->
    effect: Effect ->
    shadowParams: ShadowEffectParams ->
    viewProj: Matrix ->
    draws: ShadowModelPartDraw array ->
    count: int ->
    shouldRender: (int -> bool) ->
      unit

  val renderSkinnedSpan:
    gd: GraphicsDevice ->
    effect: Effect ->
    shadowParams: ShadowEffectParams ->
    viewProj: Matrix ->
    boneScratch: Matrix array ->
    draws: ShadowSkinnedDraw array ->
    count: int ->
    shouldRender: (int -> bool) ->
      unit

  val renderInstancedSpan:
    gd: GraphicsDevice ->
    effect: Effect ->
    shadowParams: ShadowEffectParams ->
    viewProj: Matrix ->
    res: ShadowResources ->
    draws: ShadowInstancedDraw array ->
    count: int ->
    shouldRender: (int -> bool) ->
      unit

  /// <summary>
  /// Renders skinned + instanced casters through the depth effect's
  /// <c>DepthSkinnedInstanced</c> technique: per chunk (≤ <c>PaletteTexture.MaxHeight</c>
  /// instances) the chunk's bone matrices arrive via the shared
  /// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/> palette textures
  /// (staged + uploaded once per frame across both passes) and the instance stream
  /// carries each instance's palette row. On DX12 (no working vertex texture fetch)
  /// the <c>DepthSkinnedInstancedGrouped</c> technique reads the
  /// <c>bonePaletteGroup</c> constant array instead, chunked to
  /// <c>PaletteGroup.MaxMatricesDepth / boneCount</c> instances per group (the depth
  /// effect's $Globals budget is larger than the forward effect's). On the OpenGL
  /// backend (no vertex texture fetch) — and on DX12 when a skeleton exceeds the
  /// forward budget <c>PaletteGroup.MaxMatrices</c> — falls back to per-instance
  /// <c>DepthSkinned</c> draws with the bone palette uploaded as a uniform array
  /// (the threshold follows the forward pass so both passes take the same path).
  /// matModel is Identity in
  /// the instanced path — the per-instance world matrix on stream 1 IS the model
  /// transform (same convention as DepthInstanced).
  /// </summary>
  val renderSkinnedInstancedSpan:
    gd: GraphicsDevice ->
    effect: Effect ->
    shadowParams: ShadowEffectParams ->
    viewProj: Matrix ->
    res: ShadowResources ->
    draws: ShadowSkinnedInstancedDraw array ->
    count: int ->
    shouldRender: (int -> bool) ->
      unit

  /// <summary>
  /// Saves the caller's render-target bindings into the pooled scratch (resized only when the
  /// bound count changes) — avoids <c>GetRenderTargets()</c>'s per-call array allocation, which
  /// would otherwise happen once per shadow/depth pass (N per multi-camera-block frame).
  /// Restore with <c>SetRenderTargets</c> on the returned array.
  /// </summary>
  val saveRenderTargets:
    gd: GraphicsDevice -> res: ShadowResources -> RenderTargetBinding array

  /// <summary>
  /// Renders collected casters into the shadow atlas from each registered light's view-projection.
  /// Filters to <c>CastsShadow = true</c> entries and frustum-culls per caster (primitives only;
  /// skinned/model-part/instanced draw unconditionally as before). Saves/restores device state.
  /// </summary>
  val renderAtlasCasters:
    gd: GraphicsDevice ->
    res: ShadowResources ->
    biasCfg: ShadowBiasConfig ->
    depthEffect: Effect ->
    depthParams: ShadowEffectParams ->
      unit

  /// <summary>
  /// Renders ALL collected opaque geometry from a camera view-projection into an R32F depth target
  /// (NDC z in [0,1], 1.0 = far). No frustum cull (the camera frustum already bounds the visible
  /// scene), no <c>CastsShadow</c> filter — every opaque draw contributes to depth so post-process
  /// distance effects (fog, DOF, SSAO) get correct per-pixel distance. Saves/restores device state.
  /// </summary>
  val renderSceneDepth:
    gd: GraphicsDevice ->
    res: ShadowResources ->
    depthEffect: Effect ->
    depthParams: ShadowEffectParams ->
    viewProj: Matrix ->
    depthTarget: RenderTarget2D ->
      unit

  /// <summary>
  /// Registers shadow-casting lights (dir → point → spot) into the atlas and returns the number
  /// of casters that fit. The flat shader-array index == registration order (matches
  /// <c>PrepareUniforms</c>). Returns 0 when the atlas is full or no caster registered.
  /// </summary>
  val registerCasters:
    atlasCfg: ShadowAtlasConfig ->
    res: ShadowResources ->
    lights: LightBuffers ->
    activeCamera: Camera3D ->
      int

  /// <summary>
  /// Copies shadow atlas data (view-projections, UV offsets, biases, texel size, atlas texture)
  /// into the PBR effect's shadow uniform group so the forward pass can sample shadows.
  /// </summary>
  val uploadShadowUniforms:
    gd: GraphicsDevice ->
    res: ShadowResources ->
    atlasCfg: ShadowAtlasConfig ->
    pbrParams: PbrEffectParams voption ->
    hasDirCaster: bool ->
      unit

  /// <summary>Loads the DepthShadow effect on first use (no-op once loaded).</summary>
  val ensureDepthEffect: gd: GraphicsDevice -> res: ShadowResources -> unit

  /// <summary>Per-run inputs to
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowPass.run"/>, bundled so the pass's
  /// signature stops growing one parameter per concern. A struct — built per call, no
  /// allocation.</summary>
  [<NoComparison>]
  [<Struct>]
  type internal ShadowPassArgs = {
    Lights: LightBuffers
    PbrParams: PbrEffectParams voption
    Buffer: RenderBuffer3D
    StartIndex: int
    EndIndex: int
    InitialCastEnabled: bool
    Camera: Camera3D
    NeedsDepth: bool
    Precollected: bool
  }

  /// <summary>
  /// Runs the shadow pass: scans lights, collects opaque geometry from the buffer range
  /// <c>[StartIndex, EndIndex)</c> (shared with scene-depth, skipped when
  /// <c>Precollected</c> — the single-camera pre-scan already collected), registers casters
  /// into the atlas, renders depth, and uploads shadow uniforms to the PBR effect. When
  /// <c>NeedsDepth</c> is true, geometry is collected even without a shadow-casting light so
  /// <c>renderSceneDepth</c> can reuse it. Only the first directional light can cast (it is
  /// the one the shader lights with).
  /// </summary>
  val run:
    gd: GraphicsDevice ->
    atlasCfg: ShadowAtlasConfig ->
    biasCfg: ShadowBiasConfig ->
    res: ShadowResources ->
    args: ShadowPassArgs ->
      ShadowResult voption
