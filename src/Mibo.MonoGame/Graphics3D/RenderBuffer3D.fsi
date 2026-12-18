namespace Mibo.Elmish.Graphics3D

open System
open System.Buffers
open System.Collections.Generic

/// <summary>
/// An allocation-friendly buffer for 3D render commands.
/// </summary>
/// <remarks>
/// Commands are accumulated each frame via <see cref="M:Mibo.Elmish.Graphics3D.RenderBuffer3D.Add"/>,
/// then executed in insertion order by the active pipeline.
/// The pipeline may re-sort internally if needed for state efficiency (e.g., front-to-back,
/// material batching), but the buffer itself does not impose an order.
///
/// Uses <see cref="T:System.Buffers.ArrayPool`1"/> for the backing store to avoid per-frame
/// heap allocations.
///
/// The buffer is designed to be cleared and repopulated each frame.
/// <see cref="M:Mibo.Elmish.Graphics3D.RenderBuffer3D.Clear"/> resets the count
/// without deallocating the internal array.
/// </remarks>
type RenderBuffer3D =
  new: [<OptionalArgument; Struct>] capacity: int voption -> RenderBuffer3D
  /// <summary>The number of commands currently in the buffer.</summary>
  member Count: int
  /// <summary>
  /// Number of <c>PostProcess</c>/<c>PostProcessWithDepth</c> commands added since the last
  /// <c>Clear</c>. Lets a pipeline skip the post-process drain (and its per-frame allocation) when
  /// the view emits none.
  /// </summary>
  member PostProcessCount: int
  /// <summary>
  /// Number of <c>PostProcessWithDepth</c> commands added since the last <c>Clear</c>. When &gt; 0,
  /// the pipeline produces a camera-POV depth target this frame so depth-needing effects (fog,
  /// depth-of-field, SSAO) can sample <c>PostProcessContext3D.Depth</c>. Zero on frames with only
  /// color-only <c>PostProcess</c> actions, so the depth pass is skipped entirely.
  /// </summary>
  member DepthPostProcessCount: int
  /// <summary>
  /// Number of <c>BeginCamera</c>/<c>BeginCameraConfig</c> commands added since the last
  /// <c>Clear</c>. Lets a pipeline skip the per-camera-block plan (and its allocations) for
  /// single-camera frames.
  /// </summary>
  member CameraBlockCount: int
  /// <summary>
  /// Number of light commands with <c>CastsShadows = true</c> added since the last
  /// <c>Clear</c>. A conservative gate for shadow-geometry collection: zero means no
  /// shadow-casting light exists in the buffer, so collection can be skipped outright.
  /// (Conservative because any casting directional counts, not just the first — only
  /// <c>DirLights[0]</c> can actually cast.)
  /// </summary>
  member ShadowCasterLightCount: int
  /// <summary>Gets the command at the specified index.</summary>
  member Item: i: int -> Command3D
  /// <summary>Adds a render command to the buffer.</summary>
  member Add: cmd: Command3D -> unit
  /// <summary>
  /// Rents a <c>Matrix[]</c> from the shared <see cref="T:System.Buffers.ArrayPool`1"/>
  /// and tracks it for automatic return at the end of the frame. Used by the instanced
  /// draw witnesses for the scratch palette and per-command transforms copies consumed
  /// synchronously within the same frame.
  /// </summary>
  member RentMatrixArray: needed: int -> Microsoft.Xna.Framework.Matrix array
  /// <summary>
  /// Returns all rented arrays to the pool. Called automatically from <c>Clear</c>
  /// and by the renderer after the pipeline has executed for the frame.
  /// </summary>
  member ReleaseRentedArrays: unit -> unit
  /// <summary>
  /// Clears all commands from the buffer without deallocating the backing array.
  /// Call this at the start of each frame before populating with new commands.
  /// </summary>
  /// <remarks>
  /// Resets the count every frame (clearing thousands of struct-DU slots per frame
  /// is a hot-path cost we avoid), but periodically zeroes the backing array (~every
  /// 300 frames) so stale managed refs (Model/Texture2D/Effect) in slots above count
  /// can't keep unloaded assets alive indefinitely after a scene shrinks. Dispose also
  /// clears. This matches <c>RenderBuffer2D.Clear</c> and the raylib buffers.
  /// </remarks>
  member Clear: unit -> unit
  /// <summary>
  /// Sorts commands using the provided comparer.
  /// Pipelines may call this internally to optimize draw order.
  /// </summary>
  member Sort: comparer: IComparer<Command3D> -> unit
  interface System.IDisposable

// ─────────────────────────────────────────────────────────────────────────────
// Fluent Draw DSL witnesses (backing Mibo.Elmish.Graphics.Draw).
//
// One `member inline` per Core Draw member: forward to the existing Command3D
// builders, converting System.Numerics vectors to XNA at the boundary via the
// existing internal Conversions module. 3D has no layer concept — camera and
// immediate witnesses accept and ignore the layer the shared Draw members
// pass. Augmentations must live in the buffer's own file: the SRTP solver
// only considers extension members in the type's declaration group.
// ─────────────────────────────────────────────────────────────────────────────

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open System.Numerics
open Mibo.Animation
open Mibo.Elmish
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D.Pipelines
open Mibo

/// <summary>SRTP witnesses backing <see cref="T:Mibo.Elmish.Graphics.Draw"/> on the MonoGame 3D buffer.</summary>
type RenderBuffer3D with
  /// <summary>
  /// MonoGame's mesh-level draw is the effectless PrimitiveMesh. Draws the whole
  /// buffer from offset 0 — see <c>AddDrawMeshSlice</c> for shared content-pipeline
  /// buffers (multi-part models).
  /// </summary>
  [<Obsolete("AddDrawMesh draws from buffer offset 0. Use AddDrawMeshSlice to draw a part's slice of shared content-pipeline buffers (vertexOffset/startIndex); procedural meshes pass 0, 0.")>]
  member inline AddDrawMesh:
    mesh: PrimitiveMesh * transform: Matrix * material: Material3D -> unit

  /// <summary>
  /// Draws a slice of a mesh within shared content-pipeline vertex/index buffers:
  /// <c>vertexOffset</c> is the part's first vertex (<c>baseVertex</c>) and
  /// <c>startIndex</c> the part's first index. Self-contained buffers pass 0, 0.
  /// </summary>
  /// <remarks>
  /// The mesh record must describe the part, not the whole shared buffer:
  /// <c>PrimitiveCount</c> is the part's triangle count (the draw is sized by
  /// it) and <c>Bounds</c> is the part's local-space bounding sphere (the
  /// shadow pass frustum-culls by it).
  /// </remarks>
  member inline AddDrawMeshSlice:
    mesh: PrimitiveMesh *
    transform: Matrix *
    material: Material3D *
    vertexOffset: int *
    startIndex: int ->
      unit

  /// <summary>
  /// Draws many instances of the same mesh, whole buffers from offset 0 — see
  /// <c>AddDrawInstancedSlice</c> for shared content-pipeline buffers.
  /// </summary>
  [<Obsolete("AddDrawInstanced draws from buffer offset 0. Use AddDrawInstancedSlice to draw a part's slice of shared content-pipeline buffers (vertexOffset/startIndex); procedural meshes pass 0, 0.")>]
  member inline AddDrawInstanced:
    mesh: PrimitiveMesh *
    transforms: Matrix array *
    material: Material3D *
    instanceCount: int *
    colors: Microsoft.Xna.Framework.Color array voption ->
      unit

  /// <summary>
  /// Draws many instances of a slice of a mesh within shared content-pipeline
  /// vertex/index buffers: <c>vertexOffset</c> is the part's first vertex
  /// (<c>baseVertex</c>) and <c>startIndex</c> the part's first index.
  /// Self-contained buffers pass 0, 0.
  /// </summary>
  /// <remarks>
  /// The mesh record must describe the part, not the whole shared buffer:
  /// <c>PrimitiveCount</c> is the part's triangle count (the draw is sized by
  /// it) and <c>Bounds</c> is the part's local-space bounding sphere (the
  /// shadow pass frustum-culls by it).
  /// </remarks>
  member inline AddDrawInstancedSlice:
    mesh: PrimitiveMesh *
    transforms: Matrix array *
    material: Material3D *
    instanceCount: int *
    colors: Microsoft.Xna.Framework.Color array voption *
    vertexOffset: int *
    startIndex: int ->
      unit

  member inline AddDrawModel: model: Model * transform: Matrix -> unit

  member inline AddDrawModelWith:
    model: Model * transform: Matrix * material: Material3D -> unit

  member inline AddDrawModelWithPerMesh:
    model: Model *
    transform: Matrix *
    [<InlineIfLambda>] resolver: (int -> Material3D) ->
      unit

  /// MonoGame animated draw: derives the bone palette from the state, or reuses
  /// a caller-evaluated pose shared with bone queries and attachment draws.
  member inline AddAnimatedModel:
    am: AnimatedModel * transform: Matrix * pose: BonePose voption -> unit

  member inline AddAnimatedModelWith:
    am: AnimatedModel *
    transform: Matrix *
    material: Material3D *
    pose: BonePose voption ->
      unit

  member inline AddAnimatedModelWithPerMesh:
    am: AnimatedModel *
    transform: Matrix *
    [<InlineIfLambda>] resolver: (int -> Material3D) *
    pose: BonePose voption ->
      unit

  /// <summary>
  /// Skinned + instanced draw: one draw call for N instances of the same
  /// animated model, each with its own pose. <paramref name="poses"/> carries
  /// one caller-evaluated <c>BonePose</c> per instance (share them with bone
  /// queries / attachment draws); the witness flattens the per-instance
  /// palettes into the command's instance-major array. The instance count is
  /// <c>min(transforms.Length, poses.Length)</c>; 0 (or a boneless model —
  /// use <c>instanced</c> for those) emits nothing. On the OpenGL backend the
  /// pipeline falls back to per-instance skinned draws. Each pose's
  /// <c>Palette</c> must hold at least one matrix per bone: a longer palette
  /// truncates to its first <c>boneCount</c> entries, a shorter one throws
  /// <see cref="T:System.ArgumentException"/>.
  /// Both <paramref name="transforms"/> and the palettes are copied into
  /// pooled arrays at record time, so the caller may freely reuse or refill
  /// its arrays once this call returns.
  /// </summary>
  member inline AddAnimatedModelInstanced:
    am: AnimatedModel *
    transforms: Matrix array *
    poses: BonePose array *
    material: MaterialOverride voption *
    colors: Microsoft.Xna.Framework.Color array voption ->
      unit

  /// Draws a static mesh parented to a bone of an animated model. World =
  /// localTransform * boneWorld * transform (row-vector composition — the
  /// attachment inherits the instance's full world transform). An unknown bone
  /// is a no-op: no command is emitted. Pass the same pose given to
  /// AddAnimatedModel to avoid a second pose evaluation this frame.
  member inline AddAttachedMesh:
    am: AnimatedModel *
    bone: BoneRef *
    localTransform: Matrix *
    mesh: PrimitiveMesh *
    material: Material3D *
    transform: Matrix *
    pose: BonePose voption ->
      unit

  member inline AddBillboard:
    texture: Texture2D *
    position: Vector3 *
    size: Vector2 *
    color: Color *
    rotation: float32 *
    sourceRect: Rectangle *
    blend: BlendMode voption ->
      unit

  member inline AddBillboardBatch:
    textures: Texture2D array *
    positions: Microsoft.Xna.Framework.Vector3 array *
    sizes: Microsoft.Xna.Framework.Vector2 array *
    colors: Microsoft.Xna.Framework.Color array *
    count: int *
    rotations: float32 array *
    sourceRects: Microsoft.Xna.Framework.Rectangle array *
    blend: BlendMode voption ->
      unit

  member inline AddLine3D:
    start: Vector3 * finish: Vector3 * color: Color -> unit

  member inline AddBeginCamera:
    camera: Camera3D * _layer: int<RenderLayer> -> unit

  member inline AddBeginCameraConfig:
    config: Camera3DConfig * _layer: int<RenderLayer> -> unit

  member inline AddEndCamera: _layer: int<RenderLayer> -> unit
  member inline AddSetShadowOrigin: origin: Vector3 -> unit
  member inline AddEnableShadows3D: unit -> unit
  member inline AddDisableShadows3D: unit -> unit
  member inline AddBeginEffect: effect: Effect -> unit
  member inline AddEndEffect: unit -> unit
  member inline AddSetAmbientLight: light: AmbientLight3D -> unit
  member inline AddDirectionalLight: light: DirectionalLight3D -> unit
  member inline AddPointLight: light: PointLight3D -> unit
  member inline AddSpotLight: light: SpotLight3D -> unit

  member inline AddDrawImmediate:
    [<InlineIfLambda>] action: (SceneContext -> unit) * _layer: int<RenderLayer> ->
      unit

  member inline AddPostProcess:
    [<InlineIfLambda>] action: (PostProcessContext3D -> unit) -> unit

  member inline AddPostProcessWithDepth:
    [<InlineIfLambda>] action: (PostProcessContext3D -> unit) -> unit
