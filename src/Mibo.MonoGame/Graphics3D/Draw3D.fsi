namespace Mibo.Elmish.Graphics3D

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Animation
open Mibo.Elmish
open Mibo.Elmish.Graphics2D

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
/// |> Draw3D.addPointLight { Position = pos; Color = Color.White; Intensity = 1f; Radius = 10f; Falloff = 2f; CastsShadows = false; ShadowBias = ValueNone }
/// |> Draw3D.endCamera
/// |> Draw3D.drop
/// </code>
/// </para>
/// </remarks>
[<System.Obsolete("Draw3D is deprecated; use the new Mibo.Elmish.Graphics API instead.")>]
module Draw3D =
  /// <summary>
  /// Draws a static model with a world transform. Auto-PBR + lights + shadows; the model's
  /// baked native effect is read via <c>Material3D.fromModelMeshPart</c> so the model keeps its
  /// authored look when the pipeline swaps to the PBR effect.
  /// </summary>
  val inline drawModel:
    model: Model ->
    transform: Matrix ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a static model with a whole-model <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/>
  /// override — every mesh part uses <paramref name="material"/> instead of its authored material.
  /// Auto-PBR + lights + shadows.
  /// </summary>
  val inline modelWith:
    model: Model ->
    transform: Matrix ->
    material: Material3D ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a static model with a per-mesh-part material resolver. <paramref name="resolver"/>
  /// is indexed by a flat counter over <c>model.Meshes × MeshParts</c> in pipeline iteration order.
  /// Auto-PBR + lights + shadows.
  /// </summary>
  val inline modelWithPerMesh:
    model: Model ->
    transform: Matrix ->
    [<InlineIfLambda>] resolver: (int -> Material3D) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws an animated model. The 3D analog of the 2D <c>litAnimatedSprite</c>: takes the
  /// runtime state value (<see cref="T:Mibo.Animation.AnimatedModel"/>) + a transform, derives
  /// the bone palette internally from the state, and emits a <c>DrawAnimatedModel</c> command.
  /// Auto-PBR + lights + shadows; skinned parts use the PBR <c>Skinned</c> technique. The caller
  /// never handles a <c>Matrix[]</c> — bone computation happens here, at draw-recording time.
  /// </summary>
  val drawAnimatedModel:
    am: AnimatedModel ->
    transform: Matrix ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws an animated model with a whole-model <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/>
  /// override. Bone palette is derived internally from the state, same as <c>drawAnimatedModel</c>.
  /// </summary>
  val inline animatedModelWith:
    am: AnimatedModel ->
    transform: Matrix ->
    material: Material3D ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws an animated model with a per-mesh-part material resolver (flat index over
  /// <c>model.Meshes × MeshParts</c>). Bone palette is derived internally from the state.
  /// </summary>
  val inline animatedModelWithPerMesh:
    am: AnimatedModel ->
    transform: Matrix ->
    [<InlineIfLambda>] resolver: (int -> Material3D) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws an effectless <see cref="T:Mibo.Elmish.Graphics3D.PrimitiveMesh"/> with a PBR material.
  /// Auto-PBR + lights + shadows.
  /// </summary>
  val inline drawPrimitive:
    mesh: PrimitiveMesh ->
    transform: Matrix ->
    material: Material3D ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws static instanced bulk (terrain/props) of an effectless
  /// <see cref="T:Mibo.Elmish.Graphics3D.PrimitiveMesh"/>. Auto-PBR + lights + shadows.
  /// Historically used by the now-obsolete <c>CellGridRenderer3D</c>/<c>HexGrid3DRenderer</c>
  /// after camera culling; draw your own instance data with it.
  /// </summary>
  val inline drawInstanced:
    mesh: PrimitiveMesh ->
    transforms: Matrix array ->
    material: Material3D ->
    instanceCount: int ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Draws a mesh part with a user-supplied <see cref="T:Microsoft.Xna.Framework.Graphics.Effect"/>
  /// (escape hatch). The pipeline sets <c>World</c> from the transform and <c>View</c>/<c>Projection</c>
  /// from the active camera, applies the effect's current technique pass, and draws the part.
  /// The caller owns lighting and material parameters on the effect.
  /// </summary>
  val inline drawMeshEffect:
    meshPart: ModelMeshPart ->
    transform: Matrix ->
    effect: Effect ->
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
  /// are shaded by <paramref name="effect"/> instead of the default PBR effect. The effect inherits
  /// the gathered scene data (camera matrices, lights, material, bones) — <b>not</b> the PBR shader
  /// itself: it need only declare the uniform subset it consumes, and absent uniforms
  /// are skipped. This lets a toon/cel/wireframe effect reuse the scene's camera + lighting without
  /// re-implementing the gather. The scope closes at <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.endEffect"/>
  /// or automatically at the next <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.endCamera"/> (scopes do not
  /// persist across cameras).
  /// </summary>
  /// <remarks>
  /// <b>Shadows + lights + animation are inherited by declaration.</b> The scene gather (camera,
  /// lights, the shadow pass output, material, bones, and the frame's elapsed <c>time</c>) is uploaded
  /// to the user effect by name via <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SceneUpload"/>: an
  /// effect that declares the matching uniforms (e.g. <c>dirLightDir</c>, <c>boneMatrices</c>,
  /// <c>shadowViewProjs</c>, <c>shadowAtlas</c>, <c>time</c>) inherits and samples them; one that declares
  /// none of them is unaffected. So a toon/water scope can opt into shadows, skinned animation, and a
  /// shader animation clock simply by declaring those uniforms.
  /// <para>
  /// <see cref="M:Mibo.Elmish.Graphics3D.Draw3D.drawInstanced"/> inside a scope is shaded by the user
  /// effect when it exposes an <c>Instanced</c> technique (the instancing opt-in); an effect that
  /// doesn't falls back to the PBR instanced path. Skinned + instanced draws are supported
  /// on all backends (palette texture on raylib/DX11/Vulkan, grouped-uniform constant array
  /// on DX12, per-instance fallback on OpenGL). See
  /// <c>docs/graphics3d/instancing.md</c>.
  /// </para>
  /// </remarks>
  val inline beginEffect:
    effect: Effect -> buffer: RenderBuffer3D -> RenderBuffer3D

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
  /// Runs a fully-custom draw with raw device access AND the scene data the pipeline gathered this
  /// frame. The callback receives a <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.SceneContext"/> — the
  /// graphics device, the active camera (view/projection/config), the accumulated lights, the shadow
  /// pass output, and the elapsed time — so a custom effect (water/refraction, screen-space, multi-pass)
  /// can read the scene without re-implementing the gather. The pipeline restores the viewport + camera
  /// scope around the callback; any other device state you mutate is your responsibility.
  /// </summary>
  /// <param name="action">A callback invoked once with the frame's <c>SceneContext</c>.</param>
  val inline drawImmediate:
    [<InlineIfLambda>] action: (Pipelines.SceneContext -> unit) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>
  /// Enqueues a color-only post-process pass. The action runs once, after the whole scene renders
  /// to an offscreen target; it receives a <see cref="T:Mibo.Elmish.Graphics3D.PostProcessContext3D"/>
  /// carrying the scene texture, a fullscreen quad, and the device. <c>Context.Depth</c> is
  /// <c>ValueNone</c> — no scene-depth pass runs. The action binds its effect, sets model-derived
  /// parameters, binds <c>Source</c> to the sampler, and calls <c>Quad.Draw(effect)</c>. Emit it
  /// conditionally from the view based on game state. Chain multiple passes — they ping-pong in
  /// buffer order, the last drawing to the back-buffer.
  ///
  /// Use this for effects that don't sample depth (desaturation, vignette, blur) so the framework
  /// skips depth production entirely. For distance effects (fog, depth-of-field, SSAO) use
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
  /// chains in buffer order), but when at least one such action is present the pipeline also renders
  /// scene depth to an R32F target and exposes it via <c>Context.Depth</c>. Sample it (linearize with
  /// the camera's near/far) for distance effects. Prefer plain <c>postProcess</c> for effects that
  /// don't read depth, so the depth pass is skipped.
  /// </summary>
  /// <param name="action">Invoked once per frame with the post-process context (Depth populated).</param>
  val inline postProcessWithDepth:
    [<InlineIfLambda>] action: (PostProcessContext3D -> unit) ->
    buffer: RenderBuffer3D ->
      RenderBuffer3D

  /// <summary>Terminal function that discards the buffer, silencing the unused-value warning. Does nothing.</summary>
  val inline drop: _buffer: RenderBuffer3D -> unit
