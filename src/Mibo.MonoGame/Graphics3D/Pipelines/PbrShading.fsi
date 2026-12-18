namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities
open Mibo.Elmish
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D

/// <summary>
/// Structural identity key for a <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/> — texture map
/// references + scalar/color fields. Used to skip uniform re-uploads when consecutive PBR draws
/// share the same material (mirrors the canonical raylib MaterialKey short-circuit). Texture fields
/// use reference equality (a Texture2D has no stable numeric ID on MonoGame, unlike raylib's .Id).
/// </summary>
[<NoComparison>]
[<Struct>]
type internal MaterialKey = {
  AlbedoMap: Texture2D
  RoughnessMap: Texture2D
  MetallicMap: Texture2D
  NormalMap: Texture2D
  EmissionMap: Texture2D
  AlbedoColor: Color
  Roughness: float32
  Metallic: float32
  EmissionColor: Color
  Opacity: float32
  TilingX: float32
  TilingY: float32
}

/// <summary>Per-frame scene state the PBR handlers read (passed byref, no allocation).</summary>
/// <remarks>
/// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.ForwardFrame.Lights"/> is frame-global in
/// single-camera frames; in frames with more than one camera block it is scoped to the block
/// currently being drawn (reset-with-inheritance — see
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.LightBuffers"/>).
/// </remarks>
[<NoComparison>]
[<Struct>]
type ForwardFrame = {
  /// <summary>The active light set (see type remarks).</summary>
  Lights: LightBuffers
  /// <summary>The pooled bone-palette scratch (shared with the shadow pass) for skinned draws.</summary>
  BonePaletteScratch: Matrix[]
  /// <summary>Per-light shadow atlas slots (-1 = no shadow), indexed by PointLights position.
  /// Reseated from the shadow pass output at each camera block's start.</summary>
  mutable PointShadowSlots: int[]
  /// <summary>Per-light shadow atlas slots (-1 = no shadow), indexed by SpotLights position.
  /// Reseated from the shadow pass output at each camera block's start.</summary>
  mutable SpotShadowSlots: int[]
  /// <summary>The active shadow pass output — ValueNone when no shadow-casting light / missing DepthShadow.fx.
  /// Reseated from the shadow pass output at each camera block's start.
  /// The user-effect scope (<see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrShading.shadeWithEffect"/>)
  /// uploads these uniforms by name so a custom effect can opt into shadow sampling.</summary>
  mutable Shadows: ShadowResult voption
  /// <summary>The total elapsed game time, in seconds (<c>Game.TotalGameTime.TotalSeconds</c>). Uploaded
  /// as the <c>time</c> uniform so an animated shader (water ripples, flowing textures, pulsating emissive)
  /// has a clock to read — the only animation input the scene-data contract provides.</summary>
  Time: float32
}

/// <summary>
/// A deferred transparent draw for the forward pass: a single model-mesh-part or primitive
/// draw whose resolved material has <c>0 &lt; Opacity &lt; 1</c>. Collected inline during the
/// forward pass, sorted far-to-near by camera distance, and flushed after all opaque geometry
/// with alpha blending + depth-read (opaque geometry already wrote depth; each successive
/// transparent is nearer and passes the depth test). Transparent geometry is also excluded
/// from the shadow and scene-depth gathers (see <c>ShadowPass.collectCommand</c>) — something
/// that renders blended must not write shadow depth.
/// </summary>
[<NoComparison>]
[<Struct>]
type TransparentDraw = {
  /// <summary>The model-mesh-part to draw (ValueNone for primitives).</summary>
  Part: ModelMeshPart voption
  /// <summary>The primitive mesh to draw (ValueNone for model parts).</summary>
  Mesh: PrimitiveMesh voption
  /// <summary>
  /// The first vertex of the primitive's slice within its shared buffer
  /// (<c>baseVertex</c>; 0 for self-contained buffers).
  /// </summary>
  VertexOffset: int
  /// <summary>
  /// The first index of the primitive's slice within its shared buffer
  /// (<c>startIndex</c>; 0 for self-contained buffers).
  /// </summary>
  StartIndex: int
  /// <summary>The world transform of the mesh (per-mesh world for model parts).</summary>
  World: Matrix
  /// <summary>The resolved material (override + tint already applied).</summary>
  Material: Material3D
  /// <summary>The bone palette for skinned parts (ValueNone otherwise).</summary>
  Bones: Matrix[] voption
  /// <summary>Squared distance to the camera that deferred this draw (sort key).</summary>
  DistanceSq: float32
}

/// A deferred transparent instanced batch: one draw call for the whole batch, sorted by
/// its centroid. The command carries one material, so the batch is one unit — but the
/// transparent half of a tint-alpha split carries only those instances (Filter).
[<NoComparison>]
[<Struct>]
type TransparentInstancedDraw = {
  Mesh: PrimitiveMesh
  Transforms: Matrix[]
  Colors: Color[] voption
  Material: Material3D
  InstanceCount: int
  VertexOffset: int
  StartIndex: int
  DistanceSq: float32
  /// Which instances of the command this entry draws (the transparent half of a split).
  Filter: Opacity.InstanceOpacityFilter
}

/// A deferred transparent half of a skinned + instanced command. A mixed command defers
/// up to two halves — its transparent-material parts (all instances) and the transparent
/// tint instances of its opaque parts — each re-rendered through
/// <c>drawAnimatedModelInstanced</c> with these filters.
[<NoComparison>]
[<Struct>]
type TransparentSkinnedInstancedCommand = {
  Model: Model
  Transforms: Matrix[]
  Palettes: Matrix[]
  MatOverride: MaterialOverride voption
  Colors: Color[] voption
  InstanceCount: int
  BoneCount: int
  DistanceSq: float32
  /// Which parts (draw units) this entry draws.
  UnitFilter: Opacity.SkinnedInstancedUnitFilter
  /// Which instances this entry draws.
  InstanceFilter: Opacity.InstanceOpacityFilter
}

/// A deferred transparent part of one instance from the skinned + instanced per-instance
/// fallback (OpenGL, or a DX12 skeleton over the grouped-uniform budget): the palette rides
/// the command's flat array, so the entry carries the instance index and reads its slice at
/// flush time — the per-instance scratch array the draw staged from is overwritten by the
/// next instance before the transparent pass runs.
[<NoComparison>]
[<Struct>]
type TransparentSkinnedInstanceDraw = {
  /// <summary>The model-mesh-part of one instance to draw.</summary>
  Part: ModelMeshPart
  /// <summary>The parent-bone world transform of the part's mesh for this instance.</summary>
  World: Matrix
  /// <summary>The resolved material (override + tint already applied).</summary>
  Material: Material3D
  /// <summary>The command's flat palette array (<c>instanceCount * BoneCount</c> matrices).</summary>
  Palettes: Matrix[]
  /// <summary>The row of <c>Palettes</c> this instance's palette occupies.</summary>
  InstanceIndex: int
  /// <summary>Matrices in one instance's palette (one row of <c>Palettes</c>).</summary>
  BoneCount: int
  /// <summary>Squared distance to the camera that deferred this draw (sort key).</summary>
  DistanceSq: float32
}

/// One entry of the deferred transparent list. Each case carries only the fields its
/// flush path reads — the list holds all transparent kinds, sorted by one key.
[<NoComparison>]
[<Struct>]
type TransparentEntry =
  | SingleDraw of draw: TransparentDraw
  | InstancedDraw of batch: TransparentInstancedDraw
  | SkinnedInstanceDraw of instance: TransparentSkinnedInstanceDraw
  | SkinnedInstancedCommand of command: TransparentSkinnedInstancedCommand

/// The flat palette source a per-instance fallback draw carries into deferred transparent
/// captures (private plumbing of <c>drawAnimatedModelCore</c>: the deferral site cannot
/// tell a shared scratch array from a caller-owned one without it).
[<NoComparison>]
[<Struct>]
type private FlatPaletteSource = {
  Palettes: Matrix[]
  InstanceIndex: int
  BoneCount: int
}

/// The palette a deferred transparent skinned part uploads at flush: none (the part draws
/// Standard), a caller-owned whole palette, or one instance's slice of a command's flat
/// palette array (read at flush — the scratch it came from is gone by then).
[<NoComparison>]
[<Struct>]
type private TransparentPalette =
  | NoPalette
  | WholePalette of bones: Matrix[]
  | SlicedPalette of palettes: Matrix[] * instanceIndex: int * boneCount: int

/// <summary>
/// Per-mesh-part draw state for a skinned + instanced command, resolved once per
/// command: technique, material, and matModel don't vary across chunks — with
/// DX12's small uniform groups (hundreds of chunks per frame per command) the old
/// per-chunk re-resolution multiplied string-keyed technique lookups, material
/// resolver calls, and matrix inversions by the chunk count.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal SkinnedInstancedPartInfo = {
  Part: ModelMeshPart
  IsSkinned: bool
  World: Matrix
  NormalMatrix: Matrix
  Mat: Material3D
  MatKey: MaterialKey
  UseGrouped: bool
  Technique: EffectTechnique
}

/// <summary>
/// One drawable unit of a skinned + instanced command: either an original mesh part
/// (<see cref="F:Mibo.Elmish.Graphics3D.Pipelines.PbrResources.SkinnedInstancedUnits"/>
/// entries with <c>SourcePart = ValueSome</c>) or a merged group of parts whose
/// resolved materials matched for this command (<c>SourcePart = ValueNone</c> — draw
/// the merged buffers directly, always with VertexOffset/StartIndex = 0). See
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.MergedModelParts.tryGet"/>.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal SkinnedInstancedDrawUnit = {
  VB: VertexBuffer
  IB: IndexBuffer
  VertexOffset: int
  StartIndex: int
  PrimitiveCount: int
  Info: SkinnedInstancedPartInfo
  SourcePart: ModelMeshPart voption
}

/// <summary>
/// The static half of a skinned + instanced part: everything that depends only on the
/// model's topology, the colors-presence, and the backend — resolved once per model per
/// pipeline (see <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SkinnedInstancedModelEntry"/>).
/// <c>World</c>/<c>NormalMatrix</c>/material still resolve per command: model bones and
/// part effect state are game-mutable.
/// </summary>
[<NoComparison>]
[<Struct>]
type internal SkinnedInstancedPartMeta = {
  Part: ModelMeshPart
  /// <summary>Pipeline iteration index (over ALL parts, including empty ones) — the
  /// PerMesh material resolver input.</summary>
  Index: int
  /// <summary>The part's mesh's parent-bone index (the per-command <c>World</c> lookup).</summary>
  ParentBoneIndex: int
  IsSkinned: bool
  UseGrouped: bool
  Technique: EffectTechnique
  /// <summary>The effect instance <c>IsSkinned</c>/<c>Technique</c> were derived
  /// from. Validated on every cache use — a game swapping the part's effect
  /// (a documented MonoGame pattern) forces an entry rebuild, so the skinned
  /// flag and technique choice follow the new effect.</summary>
  SourceEffect: Effect
}

/// <summary>
/// Per-model cache entry for skinned + instanced draws: the static part metadata (both
/// color modes), the part→merged-group map, and the part→info index — all built once per
/// model per pipeline instead of rebuilt per command. Keyed by model reference in a
/// ConditionalWeakTable, so entries die with the model. Validated on each use against
/// the pipeline's current effect instances (a Shutdown + reload produces new instances
/// and forces a rebuild) and against each part's current effect instance (a game
/// swapping <c>part.Effect</c> forces a rebuild, so <c>IsSkinned</c> and the technique
/// choice track the swap — see <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.SkinnedInstancedPartMeta.SourceEffect"/>).
/// </summary>
type internal SkinnedInstancedModelEntry = {
  /// <summary>Static part metadata for commands without per-instance colors.</summary>
  Plain: SkinnedInstancedPartMeta[]
  /// <summary>Static part metadata for commands with per-instance colors.</summary>
  Colored: SkinnedInstancedPartMeta[]
  MergedMap: System.Collections.Generic.Dictionary<ModelMeshPart, MergedPart>
  InfoIndex: System.Collections.Generic.Dictionary<ModelMeshPart, int>
  ForEffect: Effect voption
  ForGroupedEffect: Effect voption
}

/// <summary>
/// Owns the lazily-loaded PBR effect + cached params, the BasicEffect fallback, the instancing
/// effect + growable instance vertex buffer + staging, the MaterialKey short-circuit cache, and
/// the bone-transforms scratch — all reused across frames. Constructed once by the pipeline.
/// </summary>
type internal PbrResources =
  internal new: unit -> PbrResources
  /// <summary>The custom Cook-Torrance effect (ForwardPbr.fx), loaded lazily on first PBR draw.</summary>
  member Effect: Effect voption with get, set
  /// <summary>Cached PBR effect uniform handles (built when the effect loads).</summary>
  member Params: PbrEffectParams voption with get, set
  /// <summary>The isolated grouped-uniform PBR effect (ForwardPbrGrouped.fx), loaded lazily
  /// on DX12 only. On DX11/Vulkan/OpenGL this stays ValueNone — those backends use VTF
  /// through the main effect's SkinnedInstanced techniques. On DX12 the main effect's
  /// grouped techniques are dropped by the mgfx reflection parser, so this isolated effect
  /// carries the grouped-uniform params that survive reflection.</summary>
  member GroupedEffect: Effect voption with get, set
  /// <summary>Cached grouped-effect uniform handles (built when the grouped effect loads).</summary>
  member GroupedParams: PbrEffectParams voption with get, set
  /// <summary>BasicEffect fallback for DrawPrimitive when the PBR effect can't load (B5/B6 floor).</summary>
  member FallbackEffect: BasicEffect voption with get, set
  /// <summary>1×1 white fallback bound for absent texture maps so textureless PBR materials
  /// (e.g. <c>Material3D.colored</c>) sample white (identity multiplier) instead of null, which
  /// <c>EffectPass.Apply</c> turns into black. Created once alongside the effect.</summary>
  member WhiteTex: Texture2D voption with get, set
  /// <summary>The minimal Instanced.fx fallback (flat albedo + 1 directional), loaded lazily.</summary>
  member InstancedEffect: Effect voption with get, set
  /// <summary>Growable per-instance vertex buffer (VertexInstanceWorld rows). Grown on demand.</summary>
  member InstanceVertexBuffer: VertexBuffer voption with get, set
  /// <summary>CPU staging array — packed VertexInstanceWorld rows per instance. Grows as needed.</summary>
  member InstanceStaging: VertexInstanceWorld array with get, set
  /// <summary>Growable per-instance vertex buffer (VertexInstanceWorldColor rows) for colored
  /// instanced draws. Grown on demand; stays a DynamicVertexBuffer (see stageInstanceData).</summary>
  member InstanceColorVertexBuffer: VertexBuffer voption with get, set
  /// <summary>CPU staging array — packed VertexInstanceWorldColor rows per instance. Grows as needed.</summary>
  member InstanceColorStaging: VertexInstanceWorldColor array with get, set
  /// <summary>Growable per-instance vertex buffer (VertexInstanceWorldPalette rows) for skinned +
  /// instanced draws. Grown on demand; stays a DynamicVertexBuffer (see stageInstanceData).</summary>
  member InstancePaletteVertexBuffer: VertexBuffer voption with get, set
  /// <summary>CPU staging array — packed VertexInstanceWorldPalette rows per chunk. Grows as needed.</summary>
  member InstancePaletteStaging: VertexInstanceWorldPalette array with get, set
  /// <summary>Growable per-instance vertex buffer (VertexInstanceWorldPaletteColor rows) for colored
  /// skinned + instanced draws. Grown on demand; stays a DynamicVertexBuffer (see stageInstanceData).</summary>
  member InstancePaletteColorVertexBuffer: VertexBuffer voption with get, set
  /// <summary>CPU staging array — packed VertexInstanceWorldPaletteColor rows per chunk. Grows as needed.</summary>
  member InstancePaletteColorStaging: VertexInstanceWorldPaletteColor array with get, set
  /// <summary>Cached 2-slot binding array for SetVertexBuffers on the instanced paths
  /// (avoids the params-array allocation per call — thousands per frame on DX12).
  /// Contents are rewritten per call and consumed immediately.</summary>
  member InstanceBindings: VertexBufferBinding array with get
  /// <summary>Reusable bone-palette slice for the OpenGL / DX12-user-effect per-instance
  /// fallback of skinned + instanced draws. Grown on demand, reused across frames.</summary>
  member BoneSliceScratch: Matrix array with get, set
  /// <summary>Shared per-frame palette-chunk cache for skinned + instanced draws (aliased
  /// with the shadow pass by ForwardPipeline so each frame's palettes are staged + uploaded
  /// once, not per pass — see <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/>).</summary>
  member PaletteChunks: PaletteChunkCache with get, set
  /// <summary>Shared per-frame instance-world staging cache for skinned + instanced draws
  /// (aliased with the shadow pass by ForwardPipeline so each frame's instance rows are
  /// staged once, not per pass — DX11/Vulkan only; the DX12 grouped path stages per pass
  /// because its forward/depth chunk plans differ — see
  /// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.InstanceWorldCache"/>).</summary>
  member InstanceWorlds: InstanceWorldCache with get, set
  /// <summary>Pooled bone-palette scratch for the grouped-uniform skinned + instanced path
  /// (the DX12 fallback — SkinnedInstancedGrouped techniques). Sized to
  /// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.PaletteGroup.MaxMatrices"/>; grown on demand.</summary>
  member GroupPaletteScratch: Matrix array with get, set
  /// <summary>Pooled DX12 group descriptors ((start, count, null-texture) triples)
  /// for the grouped-uniform skinned + instanced path; grown on demand — see
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteGroup.planGroups"/>.</summary>
  member GroupChunkScratch: struct (int * int * Texture2D) array with get, set
  /// <summary>Pooled per-part invariants for skinned + instanced draws; cleared
  /// and rebuilt per command (replaces a fresh ResizeArray per command).</summary>
  member SkinnedInstancedPartInfos: ResizeArray<SkinnedInstancedPartInfo> with get
  /// <summary>Per-command draw units for skinned + instanced draws (merged groups or
  /// original parts); cleared and rebuilt per command — see
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.MergedModelParts.tryGet"/>.</summary>
  member SkinnedInstancedUnits: ResizeArray<SkinnedInstancedDrawUnit> with get

  /// <summary>Per-model cache of the static half of skinned + instanced part data
  /// (technique refs, skinned/grouped flags, merged-group map, info index) — built once
  /// per model per pipeline instead of rebuilt per command. Keyed by model reference;
  /// validated against the current effect instances per use.</summary>
  member SkinnedInstancedModelCache:
    Runtime.CompilerServices.ConditionalWeakTable<
      Model,
      SkinnedInstancedModelEntry
     > with get

  /// <summary>Scratch: handled flags for the merged-group fan-out; grown on demand,
  /// cleared per command.</summary>
  member SkinnedInstancedHandled: bool array with get, set
  /// <summary>MaterialKey short-circuit: whether the last draw's material is still current.</summary>
  member HasLastMaterial: bool with get, set
  /// <summary>Whether light uniforms need re-uploading to the PBR effect. Set at frame start;
  /// cleared after the first upload so subsequent draws in the same frame skip the cost
  /// (lights are stable within a frame — gathered once in the pre-scan).</summary>
  member LightsDirty: bool with get, set
  /// <summary>Same gate as LightsDirty but for the isolated DX12 grouped effect
  /// (ForwardPbrGrouped.fx). That effect is a separate instance with its own uniform
  /// state, so it needs its own flag. Covers light uniforms AND the shadow-atlas
  /// block: both are frame/block constants, and the shadow pass always completes
  /// before any grouped draw in the same scope. Set at the same points as
  /// LightsDirty; cleared after the first grouped draw that uploads them.</summary>
  member GroupedUniformsDirty: bool with get, set
  /// <summary>The last draw's MaterialKey (valid when HasLastMaterial).</summary>
  member LastKey: MaterialKey with get, set
  /// <summary>MaterialKey short-circuit for the DX12 grouped effect (ForwardPbrGrouped.fx).
  /// The grouped effect has its own uniform handles and is only driven by the
  /// skinned-instanced grouped path, so it needs a dedicated tracker — the main
  /// effect's HasLastMaterial/LastKey don't describe its state.</summary>
  member HasLastGroupedMaterial: bool with get, set
  /// <summary>The last grouped draw's MaterialKey (valid when HasLastGroupedMaterial).</summary>
  member LastGroupedKey: MaterialKey with get, set
  member BoneTransforms: Matrix array with get, set

  /// <summary>Per-effect memoization of the <c>Instanced</c>-technique probe (the convention
  /// ForwardPbr.fx and Instanced.fx already use). Maps every effect seen on first instanced draw
  /// inside a <c>beginEffect</c> scope to its resolved <c>Instanced</c> technique — null when the
  /// effect doesn't opt in — so neither the probe nor the technique handle is re-resolved per
  /// draw. An effect without the technique falls back to the PBR instanced path. See
  /// docs/graphics3d/instancing.md.</summary>
  member InstancedTechniques:
    Collections.Generic.Dictionary<Effect, EffectTechnique> with get, set

  /// <summary>The effect's <c>Instanced</c> technique when it opts into instancing; null
  /// otherwise. Probes + memoizes on first lookup (both outcomes); subsequent lookups are a
  /// dictionary read, never a re-probe.</summary>
  member internal TryInstancedTechnique: effect: Effect -> EffectTechnique

  /// <summary>Per-effect memoization of the <c>SkinnedInstanced</c>-technique probe (the
  /// skinned-instanced opt-in for user effects inside a <c>beginEffect</c> scope), following
  /// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.PbrResources.InstancedTechniques"/>. An effect
  /// without the technique falls back to the framework PBR skinned-instanced path.</summary>
  member SkinnedInstancedTechniques:
    Collections.Generic.Dictionary<Effect, EffectTechnique> with get, set

  /// <summary>The effect's <c>SkinnedInstanced</c> technique when it opts into skinned
  /// instancing; null otherwise. Probes + memoizes on first lookup (both outcomes).</summary>
  member internal TrySkinnedInstancedTechnique:
    effect: Effect -> EffectTechnique

/// <summary>
/// Which effect shades a skinned + instanced draw: the framework PBR effect
/// (<c>SkinnedInstanced</c>/<c>SkinnedInstancedColor</c> techniques) or a user effect inside a
/// <c>beginEffect</c> scope that opted in by declaring a <c>SkinnedInstanced</c> technique
/// (the memoized probe on <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PbrResources"/>).
/// </summary>
[<NoComparison>]
[<Struct>]
type internal SkinnedInstancedTarget =
  | PbrTarget
  | UserEffectTarget of effect: Effect * technique: EffectTechnique

/// <summary>The extracted PBR draw handlers + the user-effect scope shading path.</summary>
module internal PbrShading =
  /// <summary>Does a cached skinned + instanced entry still match the live state?
  /// The pipeline's effect instances must be the ones the entry was built against,
  /// and every part must still carry the effect instance its metadata derives from.
  /// Module-level (no closure) so the per-command validation stays allocation-free;
  /// the per-part loop is O(parts) reference compares.</summary>
  val skinnedInstancedEntryMatches:
    effect: Effect voption ->
    groupedEffect: Effect voption ->
    e: SkinnedInstancedModelEntry ->
      bool

  /// <summary>True on the OpenGL backend, which has no vertex texture fetch — skinned +
  /// instanced draws fall back to per-instance skinned draws there.</summary>
  val inline isOpenGLBackend: unit -> bool
  /// <summary>
  /// True on the DirectX 12 backend: the native runtime never delivers
  /// vertex-stage textures to the VS (the palette SRV samples zeros regardless of slot
  /// or content — the PS reads the same SRV fine), so skinned + instanced draws use the
  /// grouped-uniform <c>SkinnedInstancedGrouped</c> techniques there instead.</summary>
  val inline isDirectX12Backend: unit -> bool
  /// <summary>Builds a <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.MaterialKey"/> from a material (null for absent maps).</summary>
  val inline materialKey: mat: inref<Material3D> -> MaterialKey
  /// <summary>
  /// Lazily loads the custom PBR <c>Effect</c> on first PBR draw against the real device. Returns
  /// <c>true</c> when Effect/Params are usable; <c>false</c> when the embedded resource is missing
  /// (caller falls back to BasicEffect).
  /// </summary>
  val ensureEffect: gd: GraphicsDevice * res: PbrResources -> bool
  /// <summary>
  /// Lazily loads the isolated grouped-uniform PBR effect (ForwardPbrGrouped.fx) on DX12.
  /// On other backends this is a no-op (ValueNone stays). On DX12 the main ForwardPbr.fx's
  /// grouped-uniform params are dropped by the mgfx reflection parser; this isolated effect
  /// carries them. Returns true when the grouped effect is usable.
  /// </summary>
  val ensureGroupedEffect: gd: GraphicsDevice * res: PbrResources -> bool
  /// <summary>Extracts the cached white fallback texture (created by ensureEffect); null before load.</summary>
  val inline whiteTex: res: PbrResources -> Texture2D

  /// <summary>
  /// Handles <c>DrawModel</c>: routes every mesh part through the PBR effect. For each part the baked
  /// native effect is read into a Material3D, the part's effect is swapped to the PBR Standard technique
  /// around the draw, and lighting/shadows come from the frame's accumulated lights.
  /// </summary>
  val drawModel:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    model: Model *
    transform: Matrix *
    matOverride: MaterialOverride voption *
    transparentDraws: ResizeArray<TransparentEntry> ->
      unit

  /// <summary>Handles <c>DrawAnimatedModel</c>: Skinned technique for SkinnedEffect parts,
  /// Standard for the rest; bone palette uploaded once per draw, tail zero-filled to identity.</summary>
  val drawAnimatedModel:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    model: Model *
    transform: Matrix *
    bones: Matrix array *
    matOverride: MaterialOverride voption *
    transparentDraws: ResizeArray<TransparentEntry> ->
      unit

  /// <summary>
  /// Handles <c>DrawPrimitive</c>: PBR Standard technique with a MaterialKey short-circuit. Falls
  /// back to the BasicEffect albedo-color-only path when the PBR effect can't load (B5/B6 floor).
  /// </summary>
  val drawPrimitive:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    mesh: PrimitiveMesh *
    transform: Matrix *
    material: Material3D *
    vertexOffset: int *
    startIndex: int *
    transparentDraws: ResizeArray<TransparentEntry> ->
      unit

  /// <summary>
  /// Stages per-instance world matrices into the reusable <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorld"/>
  /// buffer (growing it on demand), uploads them, and binds the two-stream vertex layout (mesh on
  /// stream 0, per-instance rows on stream 1). Returns the clamped instance count (0 when there is
  /// nothing to draw) and the instance vertex buffer. Shared by the PBR instanced path and the
  /// user-effect instanced path so the two-stream bind lives in one place.
  /// </summary>
  /// <remarks>Does not bind indices or draw — the caller selects its effect/technique, uploads
  /// scene data, and issues <c>DrawInstancedPrimitives</c>.</remarks>
  val stageInstanceData:
    gd: GraphicsDevice *
    res: PbrResources *
    mesh: PrimitiveMesh *
    transforms: Matrix array *
    instanceCount: int ->
      struct (int * VertexBuffer)

  /// <summary>
  /// The colored counterpart of <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrShading.stageInstanceData"/>:
  /// stages per-instance world matrices + colors into the reusable
  /// <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorldColor"/> buffer (growing it on demand),
  /// uploads them, and binds the two-stream vertex layout (mesh on stream 0, colored per-instance
  /// rows on stream 1 — world on TEXCOORD1..4, color on TEXCOORD5). Instances past
  /// <paramref name="colors"/>' length are clamped to <c>Color.White</c> (identity multiplier).
  /// <paramref name="filter"/> keeps only the matching instances (opaque tints, transparent
  /// tints, or all) — the kept rows are written compacted, so the returned count can be
  /// smaller than the requested one. Returns the staged instance count (0 when nothing
  /// matched or there is nothing to draw) and the instance vertex buffer.
  /// </summary>
  /// <remarks>Does not bind indices or draw — the caller selects its effect/technique, uploads
  /// scene data, and issues <c>DrawInstancedPrimitives</c>.</remarks>
  val stageInstanceColorData:
    gd: GraphicsDevice *
    res: PbrResources *
    mesh: PrimitiveMesh *
    transforms: Matrix array *
    colors: Color array *
    instanceCount: int *
    filter: Opacity.InstanceOpacityFilter ->
      struct (int * VertexBuffer)

  /// <summary>
  /// Handles <c>DrawInstanced</c>: native hardware instancing via two vertex streams (mesh + per-
  /// instance rows). Prefers the PBR Instanced technique; falls back to minimal Instanced.fx
  /// (flat albedo + 1 directional) when the PBR effect can't load. With <c>ValueSome</c> colors the
  /// colored stream (<see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorldColor"/>, color on
  /// TEXCOORD5) is bound and the <c>InstancedColor</c> technique is used (PBR effect and the
  /// Instanced.fx fallback alike); instances past the colors array's length draw white.
  /// <c>ValueNone</c> keeps the plain <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorld"/> path.
  /// <paramref name="filter"/> stages only the matching instances (a batch split by tint alpha
  /// draws its opaque half inline and defers the transparent half — the caller classifies).
  /// </summary>
  val drawInstanced:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    mesh: PrimitiveMesh *
    transforms: Matrix array *
    colors: Color array voption *
    material: Material3D *
    instanceCount: int *
    vertexOffset: int *
    startIndex: int *
    filter: Opacity.InstanceOpacityFilter ->
      unit

  /// <summary>
  /// Draws one deferred single transparent entry (<see cref="T:Mibo.Elmish.Graphics3D.Pipelines.TransparentDraw"/>)
  /// during the forward pass's transparent flush — PBR Standard or Skinned technique by the
  /// part's baked effect, with material uniforms through the MaterialKey short-circuit.
  /// Deferred instanced batches are handled by the flush itself (it calls
  /// <c>drawInstanced</c> / <c>drawAnimatedModelInstanced</c> directly). The caller has
  /// already switched to alpha blending + depth-read. Mirrors the per-part body of
  /// <c>drawModel</c>/<c>drawAnimatedModelCore</c> minus the immediate-draw deferral branch.
  /// </summary>
  val drawTransparent:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    entry: TransparentDraw ->
      unit

  /// <summary>
  /// Draws one deferred transparent part of a single instance from the skinned + instanced
  /// per-instance fallback (<see cref="T:Mibo.Elmish.Graphics3D.Pipelines.TransparentSkinnedInstanceDraw"/>):
  /// the same path as <c>drawTransparent</c>, with the bone palette read as one slice of
  /// the command's flat palette array — the per-instance scratch the capture staged from
  /// does not survive until the flush.
  /// </summary>
  val drawTransparentSkinnedInstance:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    entry: TransparentSkinnedInstanceDraw ->
      unit

  /// <summary>
  /// Handles <c>DrawAnimatedModelInstanced</c>: one instanced draw per mesh part per chunk for
  /// N posed instances of the same animated model. On DX11/Vulkan bone palettes ride RGBA32F
  /// palette textures (one per chunk, ≤ <c>PaletteTexture.MaxHeight</c> instances per chunk —
  /// staged + uploaded once per frame via the shared
  /// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.PaletteChunkCache"/>) sampled by the
  /// <c>SkinnedInstanced</c>/<c>SkinnedInstancedColor</c> techniques; on DX12 (no working
  /// vertex texture fetch) palettes ride the <c>bonePaletteGroup</c> constant array via the
  /// <c>SkinnedInstancedGrouped</c>/<c>SkinnedInstancedGroupedColor</c> techniques, chunked
  /// to <c>PaletteGroup.MaxMatrices / boneCount</c> instances per group. <c>matModel</c>
  /// carries each mesh's parent-bone world and the per-instance world arrives on stream 1.
  /// Non-skinned parts (no bone channels on stream 0) draw through the plain
  /// <c>Instanced</c>/<c>InstancedColor</c> techniques — the extra stream-1 elements go unread.
  /// Materials resolve per part via <paramref name="matOverride"/> like
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrShading.drawAnimatedModel"/>.
  /// With a <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SkinnedInstancedTarget.UserEffectTarget"/>
  /// the skinned parts shade through the user effect (scene data uploaded by name, palette
  /// texture via <c>paletteTex</c>/<c>paletteTexSize</c>); non-skinned parts still use the
  /// framework PBR effect. Falls back to per-instance draws through the existing
  /// <c>Skinned</c> path on OpenGL (no vertex texture fetch) and for user effects on DX12
  /// (the grouped-uniform contract is framework-PBR-only) — per-instance colors then
  /// modulate the resolved material's albedo/opacity.
  /// <paramref name="unitFilter"/> and <paramref name="instanceFilter"/> select which parts
  /// and which instances draw: a command with mixed part opacities or mixed tint alphas
  /// draws its opaque half inline (the caller passes <c>OpaqueOnly</c> filters) and its
  /// transparent halves at the transparent flush. Invisible parts (Opacity &lt;= 0) never
  /// draw, whatever the filters.
  /// </summary>
  val drawAnimatedModelInstanced:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    target: SkinnedInstancedTarget *
    model: Model *
    transforms: Matrix array *
    palettes: Matrix array *
    matOverride: MaterialOverride voption *
    colors: Color array voption *
    instanceCount: int *
    boneCount: int *
    unitFilter: Opacity.SkinnedInstancedUnitFilter *
    instanceFilter: Opacity.InstanceOpacityFilter *
    deferList: ResizeArray<TransparentEntry> voption ->
      unit

  /// <summary>
  /// Shades a draw with a user-supplied <c>effect</c>: uploads the gathered scene data (matrices +
  /// material + lights + bones) via <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.SceneUpload.uploadToEffect"/>
  /// (name-resolved; absent uniforms skipped), then draws through the effect's own CurrentTechnique.
  /// The effect inherits scene DATA, not the PBR shader (v2 §3). DrawInstanced under a user scope is
  /// shaded by the user effect when it exposes an <c>Instanced</c> technique (the instancing opt-in);
  /// otherwise it falls back to the PBR instanced path. See docs/graphics3d/instancing.md.
  /// </summary>
  val shadeWithEffect:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    res: PbrResources *
    effect: Effect *
    draw: Command3D ->
      unit
