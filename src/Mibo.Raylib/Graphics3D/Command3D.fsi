namespace Mibo.Elmish.Graphics3D

open System
open System.Numerics
open Raylib_cs
open Mibo.Elmish

/// <summary>
/// Optional material override for <see cref="M:Mibo.Elmish.Graphics3D.Command3D.DrawModelWith"/>.
/// <para><c>All</c> applies one <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/> to every sub-mesh
/// (allocation-free struct field). <c>PerMesh</c> takes a resolver indexed by the pipeline's sub-mesh
/// iteration order — mesh index <c>0..model.MeshCount-1</c> on the raylib backend.</para>
/// <para>The <c>PerMesh</c> resolver is invoked several times per mesh per frame (forward pass,
/// shadow collection, and the per-frame shader-variant warm-up), with no memoization. It must be
/// pure and cheap — prefer returning a precomputed material over allocating or computing per call.</para>
/// </summary>
[<NoComparison>]
[<Struct>]
type MaterialOverride =
  | All of material: Material3D
  | PerMesh of resolver: (int -> Material3D)

/// <summary>
/// Camera-facing quad draw payload. Rotation in degrees around the view axis;
/// all-zero <c>SourceRect</c> = full texture.
/// </summary>
[<NoComparison>]
[<Struct>]
type Billboard3D = {
  Texture: Texture2D
  Position: Vector3
  Size: Vector2
  Color: Color
  Rotation: float32
  SourceRect: Rectangle
  Blend: BlendMode
}

/// <summary>Factory functions for <see cref="T:Mibo.Elmish.Graphics3D.Billboard3D"/>.</summary>
module Billboard3D =
  /// <summary>
  /// Creates a <see cref="T:Mibo.Elmish.Graphics3D.Billboard3D"/> with defaults:
  /// <c>Rotation = 0</c>, all-zero <c>SourceRect</c> (full texture), <c>Blend = BlendMode.Alpha</c>.
  /// </summary>
  val inline create:
    texture: Texture2D ->
    position: Vector3 ->
    size: Vector2 ->
    color: Color ->
      Billboard3D

/// <summary>
/// SoA billboard batch payload. <c>Rotations</c>/<c>SourceRects</c> may be null (= all defaults)
/// and are indexed defensively.
/// </summary>
[<NoComparison>]
[<Struct>]
type BillboardBatch3D = {
  Textures: Texture2D[]
  Positions: Vector3[]
  Sizes: Vector2[]
  Colors: Color[]
  Rotations: float32[]
  SourceRects: Rectangle[]
  Blend: BlendMode
  Count: int
}

/// <summary>
/// Closed set of 3D render commands. Stored in <see cref="T:Mibo.Elmish.Graphics3D.RenderBuffer3D"/>
/// and dispatched via pattern matching — no interface boxing.
/// </summary>
[<NoComparison>]
[<RequireQualifiedAccess; Struct>]
type Command3D =
  | DrawMesh of mesh: Mesh * transform: Matrix4x4 * material: Material3D
  | DrawModel of model: Model * transform: Matrix4x4
  | DrawModelWith of
    model: Model *
    transform: Matrix4x4 *
    matOverride: MaterialOverride
  | DrawBillboard of billboard: Billboard3D
  | DrawLine3D of start: Vector3 * finish: Vector3 * color: Color
  /// <summary>
  /// Skinned: one skinned-mesh draw with an explicit bone palette.
  /// <paramref name="bones"/> carries the palette in plain System.Numerics
  /// row-major layout (<c>bones[i] = InverseBindPose[i] * pose[i]</c>), NOT
  /// pre-transposed — the pipeline transposes at upload where the shader
  /// contract needs it.
  /// </summary>
  | DrawSkinnedMesh of
    mesh: Mesh *
    transform: Matrix4x4 *
    material: Material3D *
    bones: Matrix4x4[]
  | DrawMeshInstanced of
    mesh: Mesh *
    transforms: Matrix4x4[] *
    material: Material3D *
    instanceCount: int
  /// <summary>
  /// Skinned + instanced: one draw call for <paramref name="instanceCount"/> instances
  /// of the same skinned mesh, each with its own pose. <paramref name="palettes"/> is
  /// the flat per-instance bone palettes (<c>instanceCount * boneCount</c>,
  /// instance-major); the shader indexes it by <c>gl_InstanceID</c> on the palette
  /// texture. The flat instance-major palettes array carries each matrix in plain
  /// System.Numerics row-major layout
  /// (<c>palettes[i * boneCount + b] = InverseBindPose[b] * pose_i[b]</c>), NOT
  /// pre-transposed — the pipeline transposes at upload where the shader
  /// contract needs it.
  /// </summary>
  | DrawSkinnedMeshInstanced of
    mesh: Mesh *
    transforms: Matrix4x4[] *
    palettes: Matrix4x4[] *
    material: Material3D *
    instanceCount: int *
    boneCount: int
  | DrawBillboardBatch of batch: BillboardBatch3D
  | BeginCamera of camera: Camera3D
  | BeginCameraConfig of config: Camera3DConfig
  | EndCamera
  | SetShadowOrigin of origin: Vector3
  | SetAmbientLight of aLight: AmbientLight3D
  | AddDirectionalLight of AddDlight: DirectionalLight3D
  | AddPointLight of AddPlight: PointLight3D
  | AddSpotLight of AddSlight: SpotLight3D
  | EnableShadows
  | DisableShadows
  | BeginEffect of shader: Shader
  | EndEffect
  | DrawImmediate of action: (Pipelines.SceneContext -> unit)
  /// <summary>
  /// A post-process action that reads only color (<c>PostProcessContext3D.Source</c>). Emits no
  /// scene-depth production — use for color-only effects (desaturation, vignette, blur). Cheap:
  /// costs only the scene render target + ping-pong.
  /// </summary>
  | PostProcess of ppAction: (PostProcessContext3D -> unit)
  /// <summary>
  /// A post-process action that needs camera-POV scene depth (<c>PostProcessContext3D.Depth</c>) in
  /// addition to color — fog, depth-of-field, SSAO. The pipeline exposes the scene render target's
  /// depth attachment (OpenGL's depth buffer is directly sampleable, so no extra geometry pass is
  /// needed). Use plain <see cref="F:Mibo.Elmish.Graphics3D.Command3D.PostProcess"/> when an effect
  /// doesn't sample depth.
  /// </summary>
  | PostProcessWithDepth of ppAction: (PostProcessContext3D -> unit)

/// <summary>
/// Factory functions that create <see cref="T:Mibo.Elmish.Graphics3D.Command3D"/> values
/// for all 3D drawing operations.
/// </summary>
/// <remarks>
/// Each function returns a command that can be added to a <see cref="T:Mibo.Elmish.Graphics3D.RenderBuffer3D"/>.
/// Commands are stored as a closed DU for zero-allocation use in the hot path.
/// </remarks>
module Command3D =
  val inline drawMesh:
    mesh: Mesh -> transform: Matrix4x4 -> material: Material3D -> Command3D

  val inline drawModel: model: Model -> transform: Matrix4x4 -> Command3D

  val inline drawModelWith:
    model: Model ->
    transform: Matrix4x4 ->
    matOverride: MaterialOverride ->
      Command3D

  val inline drawBillboard:
    texture: Texture2D ->
    position: Vector3 ->
    size: Vector2 ->
    color: Color ->
      Command3D

  val inline drawLine3D:
    start: Vector3 -> finish: Vector3 -> color: Color -> Command3D

  /// <summary>
  /// Creates a <see cref="F:Mibo.Elmish.Graphics3D.Command3D.DrawSkinnedMesh"/>
  /// command. <paramref name="bones"/> carries the palette in plain
  /// System.Numerics row-major layout
  /// (<c>bones[i] = InverseBindPose[i] * pose[i]</c>), NOT pre-transposed —
  /// the pipeline transposes at upload where the shader contract needs it.
  /// </summary>
  val inline drawSkinnedMesh:
    mesh: Mesh ->
    transform: Matrix4x4 ->
    material: Material3D ->
    bones: Matrix4x4 array ->
      Command3D

  val inline drawMeshInstanced:
    mesh: Mesh ->
    transforms: Matrix4x4 array ->
    material: Material3D ->
    instanceCount: int ->
      Command3D

  val inline drawBillboardBatch:
    textures: Texture2D array ->
    positions: Vector3 array ->
    sizes: Vector2 array ->
    colors: Color array ->
    count: int ->
      Command3D

  val inline beginCamera: camera: Camera3D -> Command3D
  val inline beginCameraConfig: config: Camera3DConfig -> Command3D
  val inline endCamera: unit -> Command3D
  val inline setShadowOrigin: origin: Vector3 -> Command3D
  val inline setAmbientLight: light: AmbientLight3D -> Command3D
  val inline addDirectionalLight: light: DirectionalLight3D -> Command3D
  val inline addPointLight: light: PointLight3D -> Command3D
  val inline addSpotLight: light: SpotLight3D -> Command3D
  val inline enableShadows: unit -> Command3D
  val inline disableShadows: unit -> Command3D
  val inline beginEffect: shader: Shader -> Command3D
  val inline endEffect: unit -> Command3D

  val inline drawImmediate:
    action: (Pipelines.SceneContext -> unit) -> Command3D

  /// <summary>
  /// Creates a model-aware post-process pass. The action runs once per frame, after the
  /// whole scene renders to an offscreen target; it receives a <see cref="T:Mibo.Elmish.Graphics3D.PostProcessContext3D"/>
  /// with the scene texture (+ optional depth) and must draw a fullscreen quad of it.
  /// </summary>
  val inline postProcess: action: (PostProcessContext3D -> unit) -> Command3D
