namespace Mibo.Elmish.Graphics3D.Pipelines

open Microsoft.Xna.Framework
open Mibo.Elmish.Graphics3D
open Mibo.Elmish

/// <summary>
/// An immutable snapshot of a light set: the ambient slot plus the directional, point, and
/// spot light arrays. Light-state semantics are per light <i>type</i> — each kind is an
/// independent array, so a set may hold any number of directional lights.
/// </summary>
[<NoComparison>]
[<Struct>]
type BlockLightSet = {
  /// <summary>The ambient light (single slot; a later ambient command overwrites the earlier one).</summary>
  Ambient: AmbientLight3D voption

  /// <summary>The directional lights, in command order.</summary>
  DirLights: DirectionalLight3D[]

  /// <summary>The point lights, in command order.</summary>
  PointLights: PointLight3D[]

  /// <summary>The spot lights, in command order.</summary>
  SpotLights: SpotLight3D[]
}

/// <summary>The plan for one camera block (<c>BeginCamera</c>/<c>BeginCameraConfig</c> … <c>EndCamera</c>).</summary>
[<NoComparison>]
[<Struct>]
type CameraBlockPlan = {
  /// <summary>Whether the block contains at least one light command.</summary>
  HasLightCommands: bool

  /// <summary>
  /// The block's final light set. A block with light commands starts from the frame defaults
  /// and applies its own commands in-order (ambient overwrites; directional/point/spot append).
  /// A block without light commands inherits the running light set at its start: the previous
  /// block's final set plus any light commands issued between the two blocks.
  /// </summary>
  Lights: BlockLightSet

  /// <summary>The block's shadow origin override, if <c>SetShadowOrigin</c> was issued inside it (last one wins).</summary>
  ShadowOrigin: Vector3 voption

  /// <summary>The running <c>EnableShadows</c>/<c>DisableShadows</c> toggle state at the block's start.</summary>
  InitialCastEnabled: bool

  /// <summary>The buffer index of the block's first command (one past its Begin command).</summary>
  StartIndex: int

  /// <summary>The buffer index one past the block's last command (its <c>EndCamera</c>, the next
  /// Begin, or the end of the buffer) — the block's commands are the half-open range
  /// <c>[StartIndex, EndIndex)</c>.</summary>
  EndIndex: int
}

/// <summary>
/// The result of walking a <see cref="T:Mibo.Elmish.Graphics3D.RenderBuffer3D"/> once: how many
/// camera blocks the frame contains, the per-block light/shadow state, and the frame-default
/// light set that blocks with their own light commands reset to.
/// </summary>
/// <remarks>
/// Light commands outside any camera block accumulate into the frame defaults — including
/// commands between blocks (after an <c>EndCamera</c>, before the next <c>BeginCamera</c>) and
/// after the last <c>EndCamera</c> (those affect no block). Between-block commands also join the
/// running light set that blocks without their own light commands inherit.
/// <c>SetShadowOrigin</c> is scoped to the block it appears in and never leaks across blocks.
/// </remarks>
[<NoComparison>]
[<Struct>]
type BlockPlan = {
  /// <summary>The number of camera blocks in the buffer.</summary>
  BlockCount: int

  /// <summary>The per-block plans, indexed by block (in buffer order).</summary>
  Blocks: CameraBlockPlan[]

  /// <summary>The frame-default light set: every light command issued outside a camera block.</summary>
  FrameDefaults: BlockLightSet
}

type private LightAccum = {
  mutable Ambient: AmbientLight3D voption
  DirLights: ResizeArray<DirectionalLight3D>
  PointLights: ResizeArray<PointLight3D>
  SpotLights: ResizeArray<SpotLight3D>
}

type private BlockAccum = {
  mutable HasLightCommands: bool
  Lights: LightAccum
  mutable ShadowOrigin: Vector3 voption
  InitialCastEnabled: bool
  StartIndex: int
}

type private WalkState = {
  Defaults: LightAccum
  Running: LightAccum
  Blocks: ResizeArray<CameraBlockPlan>
  mutable Current: BlockAccum voption
  mutable CastEnabled: bool
}

/// <summary>Builds a <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.BlockPlan"/> from a render buffer.</summary>
module BlockPlan =
  /// <summary>
  /// The empty plan: no camera blocks, no frame defaults. Pipelines use it for single-camera
  /// frames, which skip the buffer walk (<see cref="M:Mibo.Elmish.Graphics3D.Pipelines.BlockPlan.build"/>)
  /// and its allocations entirely — every plan consumer is gated on the multi-block count.
  /// </summary>
  val empty: BlockPlan
  /// <summary>
  /// Walks the buffer once and produces the per-camera-block light/shadow plan for the frame:
  /// the block count, each block's final light set / shadow origin / initial shadow-caster
  /// toggle / buffer slice, and the frame-default light set.
  /// </summary>
  val build: buffer: RenderBuffer3D -> BlockPlan
