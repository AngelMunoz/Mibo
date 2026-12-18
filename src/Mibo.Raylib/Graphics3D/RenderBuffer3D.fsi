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
  /// the pipeline exposes the scene depth attachment to post-process actions via
  /// <c>PostProcessContext3D.Depth</c>. Zero on frames with only color-only <c>PostProcess</c>
  /// actions.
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
  /// Clears all commands from the buffer without deallocating the backing array.
  /// Call this at the start of each frame before populating with new commands.
  /// </summary>
  member Clear: unit -> unit
  /// <summary>
  /// Tracks a rented matrix array (palette or transforms copy) so it can be
  /// returned to the <see cref="T:System.Buffers.ArrayPool`1"/> after the
  /// pipeline consumes the commands. Called from the instanced draw witnesses
  /// (<c>AddDrawInstanced</c>/<c>AddAnimatedModelInstanced</c>, both inline
  /// extension members) — they cannot see primary-constructor <c>let</c>
  /// bindings, so they reach the field through this public method.
  /// </summary>
  member RegisterRentedArray: arr: Numerics.Matrix4x4 array -> unit
  /// <summary>
  /// Returns all rented palette arrays to the shared
  /// <see cref="T:System.Buffers.ArrayPool`1"/>. Called from <c>Clear</c> at
  /// frame start (safety net for arrays left over from a prior frame whose
  /// <c>finally</c> didn't run) and from the renderer's <c>finally</c> block
  /// after pipeline execution — the arrays are consumed synchronously within
  /// the same frame.
  /// </summary>
  member ReleaseRentedArrays: unit -> unit
  /// <summary>
  /// Sorts commands using the provided comparer.
  /// Pipelines may call this internally to optimize draw order.
  /// </summary>
  member Sort: comparer: IComparer<Command3D> -> unit
  interface System.IDisposable


// ─────────────────────────────────────────────────────────────────────────────
// Fluent Draw DSL witnesses (backing Mibo.Elmish.Graphics.Draw).
//
// One `member inline` per Core Draw member: construct the Command3D case
// directly (converting Mibo.Color where a command carries a color) — no
// dependency on the piped DSL or the Command3D builder module. 3D has no
// layer concept — camera/immediate witnesses accept and ignore the layer the
// shared Draw members pass. Augmentations must live in the buffer's own file:
// the SRTP solver only considers extension members in the type's declaration
// group. Everything is inline; the layer erases.
// ─────────────────────────────────────────────────────────────────────────────

open System.Numerics
open FSharp.NativeInterop
open Raylib_cs
open Mibo.Animation
open Mibo.Elmish
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D.Pipelines
open Mibo

/// <summary>SRTP witnesses backing <see cref="T:Mibo.Elmish.Graphics.Draw"/> on the raylib 3D buffer.</summary>
type RenderBuffer3D with
  member inline AddDrawMesh:
    mesh: Mesh * transform: Matrix4x4 * material: Material3D -> unit

  /// <summary>
  /// Draws static instanced bulk (terrain/props). Historically used by the
  /// now-obsolete <c>CellGridRenderer3D</c>/<c>HexGrid3DRenderer</c> after
  /// camera culling; draw your own instance data with it.
  /// </summary>
  member inline AddDrawInstanced:
    mesh: Mesh *
    transforms: Matrix4x4 array *
    material: Material3D *
    instanceCount: int *
    colors: Raylib_cs.Color array voption ->
      unit

  member inline AddDrawModel: model: Model * transform: Matrix4x4 -> unit

  member inline AddDrawModelWith:
    model: Model * transform: Matrix4x4 * material: Material3D -> unit

  member inline AddDrawModelWithPerMesh:
    model: Model *
    transform: Matrix4x4 *
    [<InlineIfLambda>] resolver: (int -> Material3D) ->
      unit

  /// raylib animated draw (legacy mutating path): applies the state's bone pose
  /// to its embedded model (raylib's UpdateModelAnimation path), then draws the
  /// model. The <paramref name="pose"/> argument is ignored — the mutating path
  /// derives nothing from a palette; use the <c>AnimatedModel</c> overload for
  /// the GPU skinning path.
  member inline AddAnimatedModel:
    state: Animation3DState * transform: Matrix4x4 * _pose: BonePose voption ->
      unit

  /// Legacy mutating path — <paramref name="_pose"/> is ignored; see the
  /// <c>Animation3DState</c> <c>AddAnimatedModel</c> overload.
  member inline AddAnimatedModelWith:
    state: Animation3DState *
    transform: Matrix4x4 *
    material: Material3D *
    _pose: BonePose voption ->
      unit

  /// Legacy mutating path — <paramref name="_pose"/> is ignored; see the
  /// <c>Animation3DState</c> <c>AddAnimatedModel</c> overload.
  member inline AddAnimatedModelWithPerMesh:
    state: Animation3DState *
    transform: Matrix4x4 *
    [<InlineIfLambda>] resolver: (int -> Material3D) *
    _pose: BonePose voption ->
      unit

  /// <summary>
  /// raylib animated draw (GPU skinning path): emits one <c>DrawSkinnedMesh</c>
  /// per sub-mesh carrying the shared bone palette — no model mutation, so the
  /// same model can be drawn with several different poses in one frame.
  /// When <paramref name="pose"/> is <c>ValueNone</c>, the pose is computed from
  /// the model's state. <paramref name="transform"/> is the full world transform
  /// (the pipeline applies it directly, like every other mesh draw —
  /// <c>model.Transform</c> is not composed in).
  /// </summary>
  member inline AddAnimatedModel:
    am: AnimatedModel * transform: Matrix4x4 * pose: BonePose voption -> unit

  /// <summary>
  /// GPU skinning path with a whole-model material override — see the
  /// <c>AnimatedModel</c> <c>AddAnimatedModel</c> overload.
  /// </summary>
  member inline AddAnimatedModelWith:
    am: AnimatedModel *
    transform: Matrix4x4 *
    material: Material3D *
    pose: BonePose voption ->
      unit

  /// <summary>
  /// GPU skinning path with a per-mesh material resolver — see the
  /// <c>AnimatedModel</c> <c>AddAnimatedModel</c> overload. The resolver receives
  /// the sub-mesh index.
  /// </summary>
  member inline AddAnimatedModelWithPerMesh:
    am: AnimatedModel *
    transform: Matrix4x4 *
    [<InlineIfLambda>] resolver: (int -> Material3D) *
    pose: BonePose voption ->
      unit

  /// <summary>
  /// GPU skinning path, instanced: one <c>DrawSkinnedMeshInstanced</c> per
  /// sub-mesh carrying the shared flat per-instance palettes — N instances,
  /// each with its own pose, in one draw call per sub-mesh.
  /// <paramref name="poses"/> carries one caller-evaluated <c>BonePose</c> per
  /// instance (share them with bone queries / attachment draws). The instance
  /// count is <c>min(transforms.Length, poses.Length)</c>; 0 emits nothing.
  /// Each pose's <c>Palette</c> must contain at least <c>boneCount</c>
  /// matrices (one per bone): longer arrays are truncated to their first
  /// <c>boneCount</c> entries, shorter ones raise
  /// <see cref="T:System.ArgumentException"/>. A boneless model
  /// (<c>boneCount</c> = 0) emits nothing on this instanced path (matches the
  /// MonoGame backend).
  /// <paramref name="material"/> overrides the authored materials
  /// (<c>MaterialOverride.All</c> / <c>MaterialOverride.PerMesh</c>).
  /// <paramref name="colors"/> is MonoGame-only — <c>ValueSome</c> raises
  /// <see cref="T:System.NotSupportedException"/>.
  /// Both <paramref name="transforms"/> and the palettes are copied into
  /// pooled arrays at record time, so the caller may freely reuse or refill
  /// its arrays once this call returns.
  /// </summary>
  member inline AddAnimatedModelInstanced:
    am: AnimatedModel *
    transforms: Matrix4x4 array *
    poses: BonePose array *
    material: MaterialOverride voption *
    colors: Raylib_cs.Color array voption ->
      unit

  /// <summary>
  /// Draws a static <paramref name="mesh"/> parented to <paramref name="bone"/>
  /// of the animated model <paramref name="am"/>. The attachment's world
  /// transform is <c>localTransform * boneWorld * transform</c> (applied
  /// left-to-right). All three matrices must be in raylib's native matrix
  /// layout — build them with <c>Raymath.*</c> ops (<c>boneWorld</c> already
  /// is, coming from <c>BonePose.WorldPoses</c>); never mix in
  /// <c>System.Numerics.Matrix4x4.*</c> results, which are the transpose of
  /// the native layout. An unknown bone is a no-op — no command
  /// is emitted. When <paramref name="pose"/> is <c>ValueNone</c>, the pose is
  /// computed from the model's state; pass the same pose given to
  /// <c>animatedModel</c> to avoid a second evaluation this frame.
  /// </summary>
  member inline AddAttachedMesh:
    am: AnimatedModel *
    bone: BoneRef *
    localTransform: Matrix4x4 *
    mesh: Mesh *
    material: Material3D *
    transform: Matrix4x4 *
    pose: BonePose voption ->
      unit

  /// <summary>
  /// Draws a skinned mesh with an explicit bone palette.
  /// <paramref name="bones"/> carries the palette in plain System.Numerics
  /// row-major layout (<c>bones[i] = InverseBindPose[i] * pose[i]</c>), NOT
  /// pre-transposed — the pipeline transposes at upload where the shader
  /// contract needs it.
  /// </summary>
  member inline AddSkinnedMesh:
    mesh: Mesh *
    transform: Matrix4x4 *
    material: Material3D *
    bones: Matrix4x4 array ->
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
    positions: Vector3 array *
    sizes: Vector2 array *
    colors: Raylib_cs.Color array *
    count: int *
    rotations: float32 array *
    sourceRects: Rectangle array *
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
  member inline AddBeginEffect: shader: Shader -> unit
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
