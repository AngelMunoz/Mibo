namespace Mibo.Elmish.Graphics3D

open System.Numerics
open Raylib_cs
open Mibo.Elmish

/// <summary>
/// Pipe-friendly drawing DSL for 3D rendering. Each function takes a
/// <see cref="T:Mibo.Elmish.Graphics3D.RenderBuffer3D"/> as its last argument,
/// adds the corresponding command, and returns the buffer for chaining.
/// </summary>
/// <remarks>
/// <para>
/// Commands are built via <see cref="T:Mibo.Elmish.Graphics3D.Command3D"/> and added to the buffer.
/// </para>
/// <para>
/// Usage:
/// <code lang="fsharp">
/// buffer
/// |> Draw3D.beginCamera worldCamera
/// |> Draw3D.drawModel model transform
/// |> Draw3D.addPointLight { Position = pos; Color = Color.White; Intensity = 1f; Radius = 10f; CastsShadows = false; ShadowBias = ValueNone }
/// |> Draw3D.endCamera
/// |> Draw3D.drop
/// </code>
/// </para>
/// </remarks>
[<System.Obsolete("Draw3D is deprecated; use the new Mibo.Elmish.Graphics API instead.")>]
module Draw3D =
  /// <summary>Draws a mesh with a world transform and material.</summary>
  val inline drawMesh:
    mesh: Mesh ->
    transform: Matrix4x4 ->
    material: Material3D ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a raylib model with a world transform.
  /// Each sub-mesh is drawn with its corresponding raylib material,
  /// converted to <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/> automatically.
  /// </summary>
  val inline drawModel:
    model: Model ->
    transform: Matrix4x4 ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a raylib model with a whole-model <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/>
  /// override — every sub-mesh uses <paramref name="material"/> instead of its authored material.
  /// </summary>
  val inline modelWith:
    model: Model ->
    transform: Matrix4x4 ->
    material: Material3D ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a raylib model with a per-sub-mesh material resolver. <paramref name="resolver"/>
  /// is indexed by mesh index (<c>0..model.MeshCount-1</c>) in pipeline iteration order.
  /// </summary>
  val inline modelWithPerMesh:
    model: Model ->
    transform: Matrix4x4 ->
    [<InlineIfLambda>] resolver: (int -> Material3D) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>Draws a billboard (camera-facing quad) with a texture.</summary>
  val inline drawBillboard:
    texture: Texture2D ->
    position: Vector3 ->
    size: Vector2 ->
    color: Color ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>Draws a 3D line between two points.</summary>
  val inline drawLine3D:
    start: Vector3 ->
    finish: Vector3 ->
    color: Color ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a skinned mesh with bone matrix data. <paramref name="bones"/>
  /// carries the palette in plain System.Numerics row-major layout
  /// (<c>bones[i] = InverseBindPose[i] * pose[i]</c>), NOT pre-transposed —
  /// the pipeline transposes at upload where the shader contract needs it.
  /// </summary>
  val inline drawSkinnedMesh:
    mesh: Mesh ->
    transform: Matrix4x4 ->
    material: Material3D ->
    bones: Matrix4x4 array ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws multiple instances of the same mesh with different transforms.
  /// Prefer this over individual <c>drawMesh</c> calls for many copies of the same mesh.
  /// </summary>
  val inline drawMeshInstanced:
    mesh: Mesh ->
    transforms: Matrix4x4 array ->
    material: Material3D ->
    instanceCount: int ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws multiple billboards in a single batch.
  /// Prefer this over individual <c>drawBillboard</c> calls for many sprites at once.
  /// </summary>
  val inline drawBillboardBatch:
    textures: Texture2D array ->
    positions: Vector3 array ->
    sizes: Vector2 array ->
    colors: Color array ->
    count: int ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>Begins a 3D camera transform.</summary>
  val inline beginCamera:
    camera: Camera3D -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Begins a 3D camera with explicit rendering config (viewport, clear, post-process).</summary>
  val inline beginCameraWith:
    config: Camera3DConfig -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Ends the current 3D camera transform.</summary>
  val inline endCamera: buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Sets the shadow origin for this frame's shadow pass.</summary>
  val inline setShadowOrigin:
    origin: Vector3 -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Enables shadow casting for subsequent geometry until disabled.</summary>
  val inline enableShadows: buffer: RenderBuffer3D -> RenderBuffer3D
  /// <summary>Disables shadow casting for subsequent geometry until re-enabled.</summary>
  val inline disableShadows: buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>
  /// Opens a per-group shading scope: draws between this and <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.endEffect"/>
  /// are shaded by <paramref name="shader"/> instead of the default PBR shader. The shader inherits
  /// the gathered scene data (camera matrices, lights, material, bones, time) — <b>not</b> the PBR
  /// shader itself: it need only declare the uniform subset it consumes, and absent uniforms
  /// are skipped. This lets a toon/cel/wireframe shader reuse the scene's camera + lighting without
  /// re-implementing the gather. The scope closes at <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.endEffect"/>
  /// or automatically at the next <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.endCamera"/> (scopes do not
  /// persist across cameras).
  /// </summary>
  /// <remarks>
  /// <b>Shadows + lights + animation are inherited by declaration.</b> The scene gather (camera,
  /// lights, the shadow pass output, material, bones, and the frame's elapsed <c>time</c>) is uploaded
  /// to the user shader by name via <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SceneUpload"/>: a
  /// shader that declares the matching uniforms (e.g. <c>dirLightDir</c>, <c>boneMatrices</c>,
  /// <c>shadowViewProjs</c>, <c>time</c>) inherits and samples them; one that declares none of them
  /// is unaffected. So a toon/water scope can opt into shadows, skinned animation, and a shader
  /// animation clock simply by declaring those uniforms.
  /// <para>
  /// <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.drawMeshInstanced"/> inside a scope is shaded by the
  /// user shader when it declares <c>in mat4 instanceTransform;</c> (the instancing opt-in); a shader
  /// that doesn't declare it falls back to the PBR instanced path. Skinned + instanced draws are
  /// supported — see <c>docs/graphics3d/instancing.md</c>.
  /// </para>
  /// </remarks>
  val inline beginEffect:
    shader: Shader -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>
  /// Closes the shading scope opened by <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.beginEffect"/>;
  /// subsequent draws revert to the default PBR path. No-op if no scope is open.
  /// </summary>
  val inline endEffect: buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Sets the ambient light for the scene.</summary>
  val inline setAmbientLight:
    light: AmbientLight3D -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Adds a directional light to the scene.</summary>
  val inline addDirectionalLight:
    light: DirectionalLight3D -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Adds a point light to the scene.</summary>
  val inline addPointLight:
    light: PointLight3D -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>Adds a spot light to the scene.</summary>
  val inline addSpotLight:
    light: SpotLight3D -> buffer: RenderBuffer3D -> RenderBuffer3D

  /// <summary>
  /// Runs a fully-custom draw with the scene data the pipeline gathered this frame. The callback
  /// receives a <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SceneContext"/> — the active camera
  /// (view/projection/config), the accumulated lights, the shadow pass output, and the elapsed time —
  /// so a custom shader (water/refraction, screen-space, multi-pass) can read the scene without
  /// re-implementing the gather. The pipeline restores the camera scope around the callback; any
  /// other raylib device state you mutate is your responsibility.
  /// </summary>
  /// <param name="action">A callback invoked once with the frame's <c>SceneContext</c>.</param>
  val inline drawImmediate:
    [<InlineIfLambda>] action: (Pipelines.SceneContext -> unit) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Enqueues a color-only post-process pass. The action runs once, after the whole scene renders
  /// to an offscreen target; it receives a <see cref="T:Mibo.Elmish.Graphics3D.PostProcessContext3D"/>
  /// with the scene texture. <c>Context.Depth</c> is <c>ValueNone</c> — no scene depth is exposed.
  /// The action must draw a fullscreen quad of <c>Source</c>. Emit it conditionally from the view
  /// based on game state (e.g. only while a hit-flash is active). Chain multiple passes — they
  /// ping-pong in buffer order, the last drawing to the back-buffer.
  ///
  /// Use this for effects that don't sample depth (desaturation, vignette, blur). For distance
  /// effects (fog, depth-of-field, SSAO) use
  /// <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.postProcessWithDepth"/>.
  /// </summary>
  /// <param name="action">Invoked once per frame with the post-process context (Depth = ValueNone).</param>
  val inline postProcess:
    [<InlineIfLambda>] action: (PostProcessContext3D -> unit) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Enqueues a post-process pass that needs camera-POV scene depth. Same lifecycle as
  /// <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.postProcess"/> (runs once after the scene renders,
  /// chains in buffer order), but when at least one such action is present the pipeline exposes the
  /// scene render target's depth attachment via <c>Context.Depth</c>. Sample it (linearize with the
  /// camera's near/far) for distance effects. Prefer plain <c>postProcess</c> for effects that
  /// don't read depth.
  /// </summary>
  /// <param name="action">Invoked once per frame with the post-process context (Depth populated).</param>
  val inline postProcessWithDepth:
    [<InlineIfLambda>] action: (PostProcessContext3D -> unit) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>Terminal function that discards the buffer, silencing the unused-value warning. Does nothing.</summary>
  val inline drop: _buffer: RenderBuffer3D -> unit
