namespace Mibo.Elmish.Graphics3D.Pipelines

#nowarn 9

open System
open System.Buffers
open System.Collections.Generic
open System.Numerics
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
open FSharp.NativeInterop
open Raylib_cs
open Mibo.Elmish
open Mibo.Elmish.Graphics3D

[<AutoOpen>]
module internal NativeHelpers =
  val inline setShaderInt: shader: Shader -> loc: int -> value: int -> unit

  val inline setShaderFloat:
    shader: Shader -> loc: int -> value: float32 -> unit

  val inline setShaderVec2: shader: Shader -> loc: int -> v: Vector2 -> unit
  val inline setShaderVec3: shader: Shader -> loc: int -> v: Vector3 -> unit
  val inline setShaderVec4: shader: Shader -> loc: int -> v: Vector4 -> unit

  val inline setShaderIVec2:
    shader: Shader -> loc: int -> x: int -> y: int -> unit

  val inline rlSetUniformInt: loc: int -> value: int -> unit

[<AutoOpen>]
module internal NormalMatrixHelpers =
  val inline computeNormalMatrix: model: Matrix4x4 -> Matrix4x4

[<NoComparison>]
[<Struct>]
type internal MaterialKey = {
  AlbedoMapId: uint
  RoughnessMapId: uint
  MetallicMapId: uint
  NormalMapId: uint
  EmissionMapId: uint
  AlbedoColor: Color
  Roughness: float32
  Metallic: float32
  EmissionColor: Color
  Opacity: float32
  TilingX: float32
  TilingY: float32
}

module internal MaterialKey =
  val inline fromMaterial3D: mat: inref<Material3D> -> MaterialKey

[<IsReadOnly; Struct>]
type internal MaterialUniforms = {
  AlbedoColor: int
  Roughness: int
  Metallic: int
  EmissionColor: int
  Opacity: int
  Tiling: int
  UseNormalMap: int
  UseEmissionMap: int
  NormalMatrix: int
}

[<IsReadOnly; Struct>]
type internal AmbientUniforms = { Color: int; Intensity: int }

[<IsReadOnly; Struct>]
type internal DirLightUniforms = {
  Dir: int
  Color: int
  Intensity: int
  CastsShadows: int
}

[<IsReadOnly; Struct>]
type internal PointLightUniforms = {
  Count: int
  Pos: int[]
  Color: int[]
  Intensity: int[]
  Radius: int[]
  Falloff: int[]
  ShadowIdx: int[]
}

[<IsReadOnly; Struct>]
type internal SpotLightUniforms = {
  Count: int
  Pos: int[]
  Dir: int[]
  Color: int[]
  Intensity: int[]
  Radius: int[]
  InnerCutoff: int[]
  OuterCutoff: int[]
  ShadowIdx: int[]
}

[<IsReadOnly; Struct>]
type internal ShadowUniforms = {
  Pass: int
  Atlas: int
  CasterCount: int
  ViewProjs: int[]
  UVOffsets: int[]
  LightPositions: int[]
  Biases: int[]
  Types: int[]
}

[<NoComparison>]
[<IsReadOnly; Struct>]
type internal ShaderLocations = {
  Shader: Shader
  Cached: bool
  Material: MaterialUniforms
  Ambient: AmbientUniforms
  DirLight: DirLightUniforms
  PointLights: PointLightUniforms
  SpotLights: SpotLightUniforms
  Shadow: ShadowUniforms
  CameraPos: int
  ShadowNormalMatrix: int
  Bones: int // -1 for non-skinned variants
  BonePalette: int // -1 for non skinned-instanced variants
  BonePaletteSize: int // -1 for non skinned-instanced variants
}

[<NoComparison>]
[<Struct>]
type internal MaterialCache =
  val mutable cache: Dictionary<MaterialKey, Material>
  val mutable LastKey: MaterialKey
  val mutable HasLast: bool
  val mutable LastMaterial: Material
  new: capacity: int -> MaterialCache

[<NoComparison>]
[<Struct>]
type internal ShaderVariant =
  val Locs: ShaderLocations
  val mutable MaterialCache: MaterialCache
  val mutable LightsDirty: bool
  val mutable LastMaterialKey: MaterialKey
  val mutable HasLastMaterial: bool
  new: locs: ShaderLocations * matCache: MaterialCache -> ShaderVariant

/// <summary>The four PBR shader variants, bundled so functions take one argument
/// instead of four. An explicit class with <c>val mutable</c> fields: real fields are
/// addressable (<c>&amp;variants.Forward</c> is a legal byref for byref callees) and
/// mutations write in place — no copies, no nulls (created eagerly; the fields start
/// as zeroed structs, the same semantics the old <c>Unchecked.defaultof&lt;ShaderVariant&gt;</c>
/// bindings had).</summary>
type internal ShaderVariants =
  internal new: unit -> ShaderVariants

  [<DefaultValue>]
  val mutable Forward: ShaderVariant

  [<DefaultValue>]
  val mutable Instanced: ShaderVariant

  [<DefaultValue>]
  val mutable Skinned: ShaderVariant

  [<DefaultValue>]
  val mutable SkinnedInstanced: ShaderVariant

/// <summary>Which PBR shader variants the current frame's buffer draws through — set
/// during the pre-scan, cleared at frame start. The shadow-uniform upload skips
/// variants no draw uses this frame (their shader state persists from the last frame
/// that did).</summary>
type internal ShaderUsage =
  internal new: unit -> ShaderUsage

  [<DefaultValue>]
  val mutable Forward: bool

  [<DefaultValue>]
  val mutable Instanced: bool

  [<DefaultValue>]
  val mutable Skinned: bool

  [<DefaultValue>]
  val mutable SkinnedInstanced: bool

  member internal Clear: unit -> unit

[<NoComparison>]
[<IsReadOnly; Struct>]
type internal ShadowDepthResources = {
  Shader: Shader
  SkinnedShader: Shader
  InstancedShader: Shader
  SkinnedInstancedShader: Shader
  Material: Material
  SkinnedMaterial: Material
  InstancedMaterial: Material
  SkinnedInstancedMaterial: Material
  NormalMatrixLoc: int
  SkinnedNormalMatrixLoc: int
  BoneLoc: int
  BonePaletteLoc: int
  BonePaletteSizeLoc: int
}

[<AutoOpen>]
module internal PaletteTextureHelpers =
  /// Maximum palette-texture height — skinned-instanced draws chunk instances so
  /// each chunk's palette texture stays within this many rows (one per instance).
  val maxPaletteTextureRows: int
  /// Texture unit the bone-palette sampler is bound to during skinned-instanced
  /// draws. 14 is free: material maps occupy units 0-10 (MAX_MATERIAL_MAPS) and
  /// the shadow atlas owns 15.
  val paletteTextureSlot: int
  /// Create an RGBA32F palette texture (point-filtered — texels are fetched
  /// exactly via texelFetch). Allocates zeroed once; contents are replaced by
  /// UpdateTexture on every use.
  val createPaletteTexture: width: int -> height: int -> Texture2D

/// <summary>
/// Pool of RGBA32F bone-palette textures for skinned-instanced draws, keyed by
/// (width, height). Textures are acquired per chunk and returned once per frame
/// (<see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexturePool.ReleaseAll"/>):
/// a chunk's texture must stay alive until the rlgl batch flushes, so reusing a
/// single texture across chunks would let a later chunk's upload overwrite texels
/// an in-flight batched draw still reads.
/// </summary>
/// <remarks>
/// Also carries a per-frame upload cache: the shadow and forward passes render
/// the same command list, so each chunk's palette slice would otherwise upload
/// twice per frame. <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexturePool.TryGetUploaded"/>
/// returns the texture a chunk already uploaded this frame (keyed by palettes
/// array reference + chunk offset + chunk count — both passes share the same
/// command arrays, and the count keeps commands that share one array with
/// different instance counts from colliding);
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PaletteTexturePool.RememberUploaded"/>
/// records it. Cleared by <c>ReleaseAll</c>.
/// </remarks>
type internal PaletteTexturePool =
  internal new: unit -> PaletteTexturePool
  member internal Acquire: width: int * height: int -> Texture2D

  /// Texture a chunk already uploaded this frame, if any.
  member internal TryGetUploaded:
    palettes: Matrix4x4 array * chunkStart: int * chunkCount: int ->
      Texture2D voption

  /// Record a chunk's freshly uploaded texture for this frame.
  member internal RememberUploaded:
    palettes: Matrix4x4 array *
    chunkStart: int *
    chunkCount: int *
    tex: Texture2D ->
      unit

  /// Growable scratch for slicing per-chunk transform runs without allocating.
  member internal GetTransformScratch: needed: int -> Matrix4x4 array

  /// Sliced transform run for a chunk already cut this frame, if any.
  member internal TryGetTransformSlice:
    transforms: Matrix4x4 array * chunkStart: int * chunkCount: int ->
      Matrix4x4 array voption

  /// Cut a chunk's transform slice into a pooled array and record it for this frame.
  member internal RememberTransformSlice:
    transforms: Matrix4x4 array * chunkStart: int * chunkCount: int ->
      Matrix4x4 array

  member internal ReleaseAll: unit -> unit
  member internal UnloadAll: unit -> unit

[<NoComparison>]
[<IsReadOnly; Struct>]
type internal FrameState = {
  Camera: Camera3D voption
  ShadowOrigin: Vector3 voption
}

[<AutoOpen>]
module internal ShadowPassHelpers =
  [<NoComparison>]
  [<Struct>]
  type MeshDraw = {
    Mesh: Mesh
    Transform: Matrix4x4
    Bones: Matrix4x4[] voption
  }

  /// A collected instanced draw for the shadow pass. Unlike individual
  /// `MeshDraw` entries, this carries the full per-instance transform array
  /// and renders via `DrawMeshInstanced` — one GPU draw call per entry,
  /// not one per instance. This is critical for instanced-heavy scenes (e.g.
  /// block-grid terrain) where unrolling would produce thousands of
  /// individual shadow draws. `Palettes` carries the flat per-instance bone
  /// palettes for skinned-instanced draws (ValueNone for plain instanced
  /// draws); entries partition by it at render time, so skinned-instanced
  /// draws go through the depth skinned-instanced shader.
  [<NoComparison>]
  [<Struct>]
  type InstancedMeshDraw = {
    Mesh: Mesh
    Transforms: Matrix4x4[]
    Palettes: Matrix4x4[] voption
    InstanceCount: int
    BoneCount: int
  }

  /// A deferred transparent draw for the forward pass: a single mesh draw whose material
  /// has <c>0 &lt; Opacity &lt; 1</c>. Transparents are not drawn inline — they are collected,
  /// sorted far-to-near by camera distance, and flushed after all opaque geometry. The PBR
  /// fragment already outputs alpha and the default ALPHA blend is always active, so the
  /// flush needs no blend-state switch; it only toggles depth writes off for the duration
  /// of the pass (see <c>flushTransparents</c>) so transparents don't occlude the geometry
  /// behind them in the depth buffer.
  [<NoComparison>]
  [<Struct>]
  type TransparentMeshDraw = {
    Mesh: Mesh
    Transform: Matrix4x4
    Bones: Matrix4x4[] voption
    Material: Material3D
    DistanceSq: float32
  }

  /// A deferred transparent instanced batch: one draw call for the whole batch, sorted
  /// by its centroid. The command carries one material, so the batch is one unit.
  [<NoComparison>]
  [<Struct>]
  type TransparentInstancedDraw = {
    Mesh: Mesh
    Transforms: Matrix4x4[]
    Material: Material3D
    InstanceCount: int
    DistanceSq: float32
  }

  /// A deferred transparent skinned + instanced batch: like <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.TransparentInstancedDraw"/>
  /// plus the flat per-instance bone palettes.
  [<NoComparison>]
  [<Struct>]
  type TransparentSkinnedInstancedDraw = {
    Mesh: Mesh
    Transforms: Matrix4x4[]
    Palettes: Matrix4x4[]
    Material: Material3D
    InstanceCount: int
    BoneCount: int
    DistanceSq: float32
  }

  /// One entry of the deferred transparent list. Each case carries only the fields its
  /// flush path reads — the list holds all transparent kinds, sorted by one key.
  [<NoComparison>]
  [<Struct>]
  type TransparentEntry =
    | SingleDraw of draw: TransparentMeshDraw
    | InstancedDraw of batch: TransparentInstancedDraw
    | SkinnedInstancedDraw of skinnedBatch: TransparentSkinnedInstancedDraw

  /// Sort key for a deferred instanced batch: squared distance from the camera to the
  /// average instance translation. The batch sorts as one unit; ordering between its
  /// instances stays submission order (the accepted batch-level approximation).
  val inline instanceCentroidDistanceSq:
    cameraPos: Vector3 * transforms: Matrix4x4 array * count: int -> float32

  /// <summary>
  /// Grow-only pooled collection of mesh draws for the shadow pass, gathered per command
  /// (<c>Begin</c> → <c>Add</c>* → <c>Finish</c>) instead of a count scan + rent-exact +
  /// fill scan: the frame's geometry is collected in ONE buffer walk (driven inline from
  /// the pipeline's pre-scan for single-camera frames, per block slice for multi-camera).
  /// Persistent across frames (grow-doubling arrays, no per-frame rent/return).
  /// </summary>
  type internal MeshDrawCollection =
    internal new: unit -> MeshDrawCollection
    /// <summary>Resets the collection for a new walk (counts and the running
    /// <c>EnableShadows</c>/<c>DisableShadows</c> state). Arrays are kept (grow-only).</summary>
    member internal Begin: initialShadowsEnabled: bool -> unit
    /// <summary>Collects one buffer command. Draws emitted while shadows are disabled are
    /// skipped (they don't cast); materials with <c>Opacity &lt; 1.0</c> are also skipped —
    /// transparent geometry doesn't cast shadows (the depth pass is binary, no alpha test,
    /// so a blended object must not write shadow depth). Instanced commands carry one
    /// material for the whole batch and are gated on it the same way.</summary>
    member internal Add: cmd: Command3D -> unit

    /// <summary>Partitions the collected mesh draws (non-skinned first, skinned at the end)
    /// and returns the spans. The arrays are this collection's own — valid until the next
    /// <c>Begin</c>; callers must not retain or return them to any pool.</summary>
    member internal Finish:
      unit ->
        struct (MeshDraw array * int * int * InstancedMeshDraw array * int)

  /// <summary>
  /// Register shadow casters for every shadow-casting light into the caller-provided slot
  /// arrays (grow-only scratch owned by the pipeline, pre-filled with -1 by the caller):
  ///  - <c>pointShadowSlots</c>: indexed by <c>lights.PointLights</c> buffer position;
  ///    value is the caster's flat shader-array index, or -1 if the light doesn't cast / atlas full.
  ///  - <c>spotShadowSlots</c>: same shape for spot lights.
  /// Returns true when at least one caster was registered.
  ///
  /// The flat index equals the order in which casters are registered (dir first, then point,
  /// then spot), which matches <c>ShadowAtlas.PrepareUniforms</c>'s flattening order — so the
  /// value uploaded to <c>pointLightShadowIdx[i]</c> indexes <c>shadowViewProjs[idx]</c> correctly.
  /// </summary>
  val collectShadowCasters:
    lights: LightBuffers *
    atlas: ShadowAtlas *
    pointShadowSlots: int array *
    spotShadowSlots: int array ->
      bool

  /// Build an orthographic camera for directional-light shadow rendering.
  val createDirectionalShadowCamera:
    caster: ShadowCasterData *
    frameState: inref<FrameState> *
    atlasCfg: ShadowAtlasConfig *
    activeCamera: Camera3D ->
      Camera3D

/// <summary>
/// Light-state transitions for multi-camera-block frames: applying one light command in-order,
/// loading a materialized light set into a live buffer set, and resetting the live buffers at a
/// camera block's start.
/// </summary>
module internal LightScoping =
  /// <summary>Applies one light command in-order: ambient overwrites; directional/point/spot append.</summary>
  val inline apply: lights: LightBuffers -> cmd: Command3D -> unit
  /// <summary>Loads a materialized light set into a live buffer set, replacing its contents.</summary>
  val inline loadSet: set: BlockLightSet -> lights: LightBuffers -> unit

  /// <summary>
  /// Advances to the next camera block and, when that block carries its own light commands,
  /// resets the live buffers to the frame defaults — the block's commands are applied in-order
  /// as the forward loop reaches them. A block without light commands leaves the live buffers
  /// untouched (inheritance). Returns whether the buffers were reset.
  /// </summary>
  val inline resetForBlock:
    plan: BlockPlan ->
    defaults: LightBuffers ->
    lights: LightBuffers ->
    blockIndex: byref<int> ->
      bool

  /// <summary>
  /// Replays the buffer's camera and light commands the way the multi-camera-block forward
  /// pass does — both buffers start empty, between-block commands accumulate into the
  /// defaults, and each block resets (own commands) or inherits at its start — returning
  /// every block's live light set at its close. Test hook pinning that live shading matches
  /// the <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.BlockPlan"/>; allocates a snapshot per
  /// block, so it is not for the hot path.
  /// </summary>
  val replay:
    buffer: RenderBuffer3D ->
    plan: BlockPlan ->
    lights: LightBuffers ->
    defaults: LightBuffers ->
      BlockLightSet array

[<AutoOpen>]
module internal PipelineFunctions =
  /// Create an empty LightBuffers instance.
  val createLightBuffers: maxPt: int * maxSp: int -> LightBuffers
  val inline colorToVec3: c: Mibo.Color -> Vector3
  val inline colorToVec4: c: Mibo.Color -> Vector4
  val inline nativeColorToVec4: c: Color -> Vector4
  /// Cache point light shader locations.
  val cachePointLightLocs: shader: Shader * maxPt: int -> PointLightUniforms
  /// Cache spot light shader locations.
  val cacheSpotLightLocs: shader: Shader * maxSp: int -> SpotLightUniforms
  /// Cache shadow shader locations.
  val cacheShadowLocs: shader: Shader * maxCasters: int -> ShadowUniforms

  /// Single parameterized location cache replacing 3x duplication.
  val cacheLocations:
    shader: Shader * maxPt: int * maxSp: int * maxCasters: int ->
      ShaderLocations

  /// Single parameterized light upload replacing 3x duplication.
  val uploadLights:
    shader: Shader *
    variant: inref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array ->
      unit

  /// Single parameterized material uniform setter replacing 3x duplication.
  val setMaterialUniforms:
    shader: Shader * matLocs: inref<MaterialUniforms> * mat3d: inref<Material3D> ->
      unit

  /// Single parameterized material cache lookup/creation replacing 3x duplication.
  val getOrCreate:
    variant: byref<ShaderVariant> *
    shader: Shader *
    mat3d: inref<Material3D> *
    key: inref<MaterialKey> ->
      Material

  /// Upload shadow atlas uniforms to a single shader.
  val uploadShadowUniformsForShader:
    shader: Shader *
    shadowLocs: inref<ShadowUniforms> *
    cameraLoc: int *
    atlas: ShadowAtlas *
    cameraPos: Vector3 *
    maxCasters: int ->
      unit

  /// <summary>
  /// Builds the shadow result from the atlas's current state: <c>ValueNone</c> when no caster
  /// registered or none fit the atlas; otherwise the packed uniforms + per-light slot mappings
  /// a custom shader reads to opt into shadow sampling.
  /// </summary>
  val inline shadowResultOf:
    atlas: ShadowAtlas ->
    atlasCfg: ShadowAtlasConfig ->
    hasCasters: bool ->
    dirCasts: bool ->
    pointSlots: int array ->
    spotSlots: int array ->
      ShadowResult voption

  /// Upload shadow atlas uniforms to the shader variants the frame actually uses.
  val uploadShadowUniforms:
    hasCasters: bool *
    variants: ShaderVariants *
    usage: ShaderUsage *
    atlas: ShadowAtlas *
    cameraPos: Vector3 *
    maxCasters: int ->
      unit

  /// Upload bone matrices to skinned shader — uses ReadOnlySpan for no-copy.
  /// Palettes arrive in plain System.Numerics row-major layout
  /// (<c>InverseBindPose[i] * pose[i]</c>); SetShaderValueMatrix expects the
  /// transposed (raylib-native) layout, so transpose each matrix here. This is
  /// the non-instanced path — at most 128 bones per draw, so the per-matrix
  /// transpose stays off the instanced hot path.
  val inline uploadBoneMatrices:
    shader: Shader * boneLoc: int * bones: ReadOnlySpan<Matrix4x4> -> unit

  /// Upload a palette slice into a palette texture: texel (boneIndex*4+c, instance)
  /// receives floats 4c..4c+3 of the instance's bone matrix. The palettes array
  /// holds <c>InverseBindPose[i] * pose[i]</c> in plain System.Numerics row-major
  /// layout — exactly the texel layout the shader's getBoneMatrix expects — so
  /// the contiguous slice uploads verbatim: one pinned copy, no staging array,
  /// no per-matrix work.
  val uploadPaletteChunk:
    palettes: Matrix4x4 array -> offset: int -> tex: Texture2D -> unit

  /// Draw a skinned-instanced mesh in chunks of at most maxPaletteTextureRows
  /// instances: upload each chunk's palette slice to a pooled palette texture,
  /// bind it to paletteTextureSlot, and issue one DrawMeshInstanced per chunk.
  /// gl_InstanceID indexes the chunk-local palette row, so the texture height
  /// matches the chunk's instance count. Chunks already uploaded this frame
  /// (e.g. by the shadow pass — both passes render the same command list) are
  /// rebound without re-uploading.
  val drawSkinnedInstancedChunks:
    pool: PaletteTexturePool *
    shader: Shader *
    bonePaletteLoc: int *
    bonePaletteSizeLoc: int *
    mesh: Mesh *
    mat: Material *
    transforms: Matrix4x4 array *
    palettes: Matrix4x4 array *
    instanceCount: int *
    boneCount: int ->
      unit

  /// Clear all light buffers.
  val inline clearLights: lights: LightBuffers -> unit

  /// <summary>Everything the frame pre-scan reads and gathers into, bundled so the
  /// walk takes (buffer, ctx) instead of a parameter per concern. Reference record —
  /// copies share the fields (light buffers, variant bundle, collection), so writes
  /// through the ctx land in place.</summary>
  type internal PreScanContext = {
    Variants: ShaderVariants
    Usage: ShaderUsage
    Lights: LightBuffers
    GatherLights: bool
    ForwardShader: Shader
    InstancedShader: Shader
    SkinnedShader: Shader
    SkinnedInstancedShader: Shader
    PpActions: ResizeArray<PostProcessContext3D -> unit> voption
    Collect: MeshDrawCollection voption
  }

  /// Warm material caches for a single material using the appropriate variant.
  val inline warmMaterial:
    variants: ShaderVariants *
    forwardShader: Shader *
    instancedShader: Shader *
    skinnedShader: Shader *
    mat: inref<Material3D> *
    variant: int ->
      unit

  /// Apply camera config: viewport and clear color.
  val applyCameraConfig:
    cfg: inref<Camera3DConfig> * gameCtx: GameContext -> unit

  /// Handle a single forward draw: begin shader, upload lights, set material, draw, end shader.
  val inline handleDrawMesh:
    shader: Shader *
    variant: byref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array *
    currentCamera: Camera3D *
    mesh: Mesh *
    transform: Matrix4x4 *
    material: Material3D ->
      unit

  /// Handle model draw: iterate meshes, upload lights once, draw each.
  val inline handleDrawModel:
    shader: Shader *
    variant: byref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array *
    currentCamera: Camera3D *
    model: Model *
    transform: Matrix4x4 *
    matOverride: MaterialOverride voption ->
      unit

  /// Handle skinned mesh draw: shader switch, lights, bones, material, draw.
  val inline handleDrawSkinnedMesh:
    shader: Shader *
    variant: byref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array *
    currentCamera: Camera3D *
    mesh: Mesh *
    transform: Matrix4x4 *
    material: Material3D *
    bones: Matrix4x4 array ->
      unit

  /// Handle instanced mesh draw: shader switch, lights, material, draw.
  val inline handleDrawMeshInstanced:
    shader: Shader *
    variant: byref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array *
    currentCamera: Camera3D *
    mesh: Mesh *
    transforms: Matrix4x4 array *
    material: Material3D *
    instanceCount: int ->
      unit

  /// Handle skinned + instanced mesh draw: shader switch, lights, material,
  /// then chunked palette-texture draws (one DrawMeshInstanced per chunk).
  /// The mvp uniform is view-projection only — raylib uploads it that way for
  /// instanced draws, since no per-instance model is pushed onto the matrix
  /// stack; the per-instance transform comes from the instanceTransform VBO.
  val inline handleDrawSkinnedMeshInstanced:
    shader: Shader *
    variant: byref<ShaderVariant> *
    lights: LightBuffers *
    maxPt: int *
    maxSp: int *
    pointShadowSlots: int array *
    spotShadowSlots: int array *
    currentCamera: Camera3D *
    pool: PaletteTexturePool *
    mesh: Mesh *
    transforms: Matrix4x4 array *
    palettes: Matrix4x4 array *
    material: Material3D *
    instanceCount: int *
    boneCount: int ->
      unit

  /// True when a billboard source rect is the all-zero sentinel (= full texture).
  val inline isZeroSourceRect: rect: Rectangle -> bool

  /// Resolve a billboard source rect: the all-zero sentinel means full texture.
  val inline resolveSourceRect:
    texture: Texture2D -> rect: Rectangle -> Rectangle

  /// Handle billboard draw using default shader.
  val inline handleDrawBillboard:
    currentCamera: Camera3D * bb: Billboard3D -> unit

  /// Handle billboard batch draw using default shader.
  val inline handleDrawBillboardBatch:
    currentCamera: Camera3D * batch: BillboardBatch3D -> unit

  /// Handle light command: add or set light, mark dirty.
  val inline handleLightCommand:
    lights: LightBuffers * command: Command3D * variants: ShaderVariants -> unit

  /// Pre-scan buffer: collect camera, lights, shadow origin, and warm material caches.
  /// Returns the frame state for shadow pass. Everything the walk reads or gathers
  /// into rides the <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ForwardPbrPipeline.PreScanContext"/>.
  val preScan: buffer: RenderBuffer3D * ctx: PreScanContext -> FrameState

  /// Render all mesh draws into a single shadow atlas region.
  /// Draws are partitioned: [0..skinnedStart) are non-skinned, [skinnedStart..meshDrawCount) are skinned.
  /// Instanced draws are rendered separately via `DrawMeshInstanced` (one GPU call per entry).
  val renderShadowRegion:
    shadowAtlas: ShadowAtlas *
    regionIndex: int *
    camera: Camera3D *
    resources: inref<ShadowDepthResources> *
    palettePool: PaletteTexturePool *
    meshDraws: MeshDraw array *
    meshDrawCount: int *
    skinnedStart: int *
    instancedDraws: InstancedMeshDraw array *
    instancedDrawCount: int ->
      unit

  /// Render the shadow pass — collect casters, render regions to atlas. Returns whether any
  /// caster was registered. The per-light shadow-slot mappings live in caller-owned grow-only
  /// arrays (the pipeline's fields), resized here when a pass sees more lights than any
  /// previous pass and reset to -1 ("no shadow") on entry.
  val runShadowPass:
    shadowAtlas: ShadowAtlas *
    atlasCfg: ShadowAtlasConfig *
    resources: inref<ShadowDepthResources> *
    palettePool: PaletteTexturePool *
    lights: LightBuffers *
    meshDraws: MeshDraw array *
    meshDrawCount: int *
    skinnedStart: int *
    instancedDraws: InstancedMeshDraw array *
    instancedDrawCount: int *
    frameState: inref<FrameState> *
    gameCtx: GameContext *
    pointSlots: byref<int array> *
    spotSlots: byref<int array> ->
      bool

/// <summary>Per-frame scene state passed to <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Shade"/>.</summary>
/// <remarks>
/// <see cref="F:Mibo.Elmish.Graphics3D.Pipelines.ForwardFrame.Lights"/> is frame-global in
/// single-camera frames; in frames with more than one camera block it is scoped to the block
/// currently being drawn (reset-with-inheritance — see
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.LightBuffers"/>), and the shadow fields are
/// reseated from that block's shadow pass at the block's start.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ForwardFrame = {
  /// <summary>The active light set (see type remarks).</summary>
  Lights: LightBuffers
  /// <summary>Per-light shadow atlas slots (-1 = no shadow), indexed by PointLights position.
  /// Reseated from the shadow pass output at each camera block's start.</summary>
  mutable PointShadowSlots: int[]
  /// <summary>Per-light shadow atlas slots (-1 = no shadow), indexed by SpotLights position.
  /// Reseated from the shadow pass output at each camera block's start.</summary>
  mutable SpotShadowSlots: int[]
  /// <summary>The active shadow pass output — ValueNone when no shadow-casting light.
  /// Reseated from the shadow pass output at each camera block's start.
  /// The user-effect scope uploads these uniforms by name so a custom shader can opt into shadows.</summary>
  mutable Shadows: ShadowResult voption
  /// <summary>Total elapsed game time, in seconds — the <c>time</c> uniform for animated shaders.</summary>
  Time: float32
}

/// <summary>
/// Abstract staged forward 3D pipeline base for the raylib backend. Implements
/// <see cref="T:Mibo.Elmish.Graphics3D.IRenderPipeline3D"/> by dispatching
/// <see cref="T:Mibo.Elmish.Graphics3D.Command3D"/> values, split into reusable stages —
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Execute"/> (orchestration),
/// the pre-scan gather, the shadow pass, and a virtual <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Shade"/>
/// for per-draw shading. The default <c>Shade</c> routes the shaded draw kinds (mesh / skinned
/// mesh / model / instanced) through the cached Cook-Torrance PBR shaders, so models and instanced
/// geometry get PBR + point/spot lights + shadows automatically. When a user-effect scope is open
/// (<c>beginEffect</c>/<c>endEffect</c>), the default <c>Shade</c> uploads the scene data to the
/// user shader by name via <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SceneUpload"/>.
/// </summary>
/// <remarks>
/// <para>
/// In frames with more than one camera block, lights and shadows are scoped per block: a block
/// that issues light commands resets to the frame defaults (light commands issued outside any
/// camera block) plus its own commands, applied in-order; a block without light commands
/// inherits the running set. Each block renders its own shadow map at its start. Single-camera
/// frames gather lights frame-globally and render one shadow map for the frame.
/// </para>
/// <para>
/// Override <c>Shade</c> to plug a different shading strategy (toon, cel, custom). The scene
/// gather, shadow pass, and forward-pass dispatch are inherited.
/// </para>
/// <para>
/// Register via:
/// <code lang="fsharp">
/// Renderer3D.create (ForwardPbrPipeline()) view
/// </code>
/// </para>
/// </remarks>
[<AbstractClass>]
type ForwardPipelineBase =
  new:
    ?maxPointLights: int *
    ?maxSpotLights: int *
    ?shadowAtlasConfig: ShadowAtlasConfig *
    ?shadowBiasConfig: ShadowBiasConfig ->
      ForwardPipelineBase

  // ----------------------------------------------------------------
  // Per-draw shading hook — overridable.
  //
  // The default implementation routes the shaded draw kinds through the cached
  // PBR fast path, or — when a user-effect scope is open (beginEffect/endEffect) —
  // name-resolved SceneUpload to the user shader. Override Shade to plug a
  // different strategy while inheriting the gather + orchestration.
  //
  // activeEffect: ValueNone on the default path → PBR; ValueSome shader → shade
  // with the user shader (it inherits scene DATA, not the PBR shader).
  //
  // PERF: the default PBR path (activeEffect = ValueNone) is dispatched inline in
  // Execute's forward loop — it does NOT route through this virtual call, to keep
  // the hot path zero-cost. Shade is invoked for user-effect scopes (ValueSome)
  // and by subclass overrides. To intercept ALL draws (including the default path),
  // override Execute instead.
  // ----------------------------------------------------------------

  /// <summary>
  /// Per-draw shading hook for user-effect scopes (beginEffect/endEffect). Override to plug a
  /// custom shading strategy (toon, cel, wireframe) while inheriting the camera/light/shadow
  /// gather and forward-pass orchestration from
  /// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Execute"/>.
  /// </summary>
  /// <remarks>
  /// The default PBR path is dispatched inline in <c>Execute</c> for performance and does not
  /// route through this virtual call. <c>Shade</c> is invoked for user-effect scopes
  /// (<c>activeEffect = ValueSome</c>). To intercept all draws including the default PBR path,
  /// override <c>Execute</c> instead.
  /// </remarks>
  /// <param name="frame">The frame's scene bundle (lights, shadow slots, shadow output, time).</param>
  /// <param name="activeEffect">ValueNone on the default PBR path; ValueSome shader when a user-effect scope is open.</param>
  /// <param name="currentCamera">The active camera.</param>
  /// <param name="draw">The draw command to shade.</param>
  abstract Shade:
    frame: ForwardFrame *
    activeEffect: Shader voption *
    currentCamera: byref<Camera3D> *
    draw: Command3D ->
      unit

  /// <summary>
  /// Default shading: PBR cached fast path (ValueNone) or name-resolved SceneUpload to the
  /// user shader (ValueSome). DrawMeshInstanced under a user scope is shaded by the user shader
  /// when it opts into instancing (<c>in mat4 instanceTransform;</c>); otherwise it falls back
  /// to the PBR instanced path.
  /// </summary>
  default Shade:
    frame: ForwardFrame *
    activeEffect: Shader voption *
    currentCamera: byref<Camera3D> *
    draw: Command3D ->
      unit

  interface IRenderPipeline3D

/// <summary>
/// The default raylib 3D forward PBR pipeline: a thin <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase"/>
/// that inherits the camera/light/shadow gather and forward-pass orchestration unchanged, using
/// the base's default Cook-Torrance PBR <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Shade"/>.
/// </summary>
/// <remarks>
/// <para>
/// Registered via:
/// <code lang="fsharp">
/// Renderer3D.create (ForwardPbrPipeline()) view
/// </code>
/// </para>
/// <para>
/// To plug a different shading strategy (toon, cel, custom), build an object expression over
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase"/> and override <c>Shade</c> —
/// the scene gather, shadow pass, and forward-pass dispatch are inherited:
/// <code lang="fsharp">
/// let toon =
///   { new ForwardPipelineBase() with
///       override _.Shade(frame, activeEffect, &amp;currentCamera, draw) = ... }
/// </code>
/// </para>
/// </remarks>
type ForwardPbrPipeline =
  new:
    ?maxPointLights: int *
    ?maxSpotLights: int *
    ?shadowAtlasConfig: ShadowAtlasConfig *
    ?shadowBiasConfig: ShadowBiasConfig ->
      ForwardPbrPipeline

  inherit ForwardPipelineBase
