namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open System.Collections.Generic
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities
open Mibo.Elmish
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics3D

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
  /// Applies one light command during the forward pass: to the live buffers always, and to the
  /// frame defaults when no camera block is open — between-block commands update the defaults,
  /// so a later block that resets sees them.
  /// </summary>
  val inline applyInOrder:
    lights: LightBuffers ->
    defaults: LightBuffers ->
    inBlock: bool ->
    cmd: Command3D ->
      unit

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

/// <summary>
/// Staged forward 3D pipeline base for the MonoGame backend. Implements
/// <see cref="T:Mibo.Elmish.Graphics3D.IRenderPipeline3D"/> by dispatching
/// <see cref="T:Mibo.Elmish.Graphics3D.Command3D"/> values, split into reusable stages —
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Execute"/> (orchestration),
/// the pre-scan gather, the shadow pass, and a virtual <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Shade"/>
/// for per-draw shading. The default <c>Shade</c> routes the shaded draw kinds (model / animated
/// model / primitive / instanced) through the custom Cook-Torrance PBR effect (<c>ForwardPbr.fx</c>),
/// so imported models and instanced geometry get PBR + point/spot lights + shadows automatically.
/// The only native-effect paths left are the billboards/lines (unlit <c>BasicEffect</c>) and
/// <c>DrawMeshEffect</c> (user-supplied effect escape hatch).
/// </summary>
/// <remarks>
/// <para>
/// Ports the dispatch skeleton of <c>Mibo.Raylib/Graphics3D/Pipelines/ForwardPbrPipeline.fs</c>,
/// adapted to MonoGame conventions (plain <c>float4x4</c>,
/// <c>mul(position, matrix)</c>, right-handed math, OpenGL SM3.0 cap).
/// <c>Material3D.fromModelMeshPart</c> reads each model part's baked native effect
/// (<c>BasicEffect</c>/<c>SkinnedEffect</c>) into a <c>Material3D</c> so the authored look
/// survives the swap to the PBR effect.
/// </para>
/// <para>
/// Lighting budget: 1 ambient + 1 directional + up to 8 point + up to 4 spot lights, all bound
/// to the PBR effect. Directional/point/spot shadows render to an <c>R32F</c> atlas
/// (<c>DepthShadow.fx</c>) and are sampled with manual 3×3 PCF. In frames with more than one
/// camera block, lights are scoped per block: a block that issues light commands resets to the
/// frame defaults (light commands issued outside any camera block) plus its own commands,
/// applied in-order; a block without light commands inherits the previous block's set.
/// Single-camera frames gather lights frame-globally.
/// </para>
/// <para>
/// Register via:
/// <code lang="fsharp">
/// Renderer3D.create (ForwardPipeline()) view
/// </code>
/// </para>
/// </remarks>
[<AbstractClass>]
type ForwardPipelineBase =
  new:
    ?shadowAtlas: ShadowAtlasConfig * ?shadowBias: ShadowBiasConfig ->
      ForwardPipelineBase

  // ----------------------------------------------------------------
  // Per-draw shading hook — overridable.
  //
  // The default implementation delegates to PbrShading.*: the cached PBR fast path for the
  // shaded draw kinds (model / animated model / primitive / instanced), or — when a user-effect
  // scope is open (BeginEffect) — name-resolved SceneUpload to the user effect. A subclass /
  // object expression overrides Shade to plug a different strategy while inheriting the
  // camera/light/shadow gather and forward-pass orchestration from Execute.
  //
  // activeEffect: ValueNone on the default path → PBR; ValueSome e → shade with the user effect
  // (it inherits scene DATA, not the PBR shader).
  // ----------------------------------------------------------------

  abstract Shade:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    activeEffect: Effect voption *
    draw: Command3D ->
      unit

  default Shade:
    gd: GraphicsDevice *
    state: byref<ForwardState> *
    frame: byref<ForwardFrame> *
    activeEffect: Effect voption *
    draw: Command3D ->
      unit

  interface IRenderPipeline3D

/// <summary>
/// The default MonoGame 3D forward pipeline: a thin <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase"/>
/// that inherits the camera/light/shadow gather and forward-pass orchestration unchanged, using
/// the base's default Cook-Torrance PBR <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ForwardPipelineBase.Shade"/>.
/// </summary>
/// <remarks>
/// <para>
/// Registered via:
/// <code lang="fsharp">
/// Renderer3D.create (ForwardPipeline()) view
/// </code>
/// </para>
/// <para>
/// To plug a different shading strategy (toon, cel, custom), build an object expression over
/// <c>ForwardPipeline()</c> and override <c>Shade</c> — the scene gather, shadow pass, and
/// forward-pass dispatch are inherited:
/// <code lang="fsharp">
/// let toon =
///   { new ForwardPipeline() with
///       override _.Shade(gd, state, frame, activeEffect, draw) = ... }
/// </code>
/// </para>
/// </remarks>
type ForwardPipeline =
  new:
    ?shadowAtlas: ShadowAtlasConfig * ?shadowBias: ShadowBiasConfig ->
      ForwardPipeline

  inherit ForwardPipelineBase
