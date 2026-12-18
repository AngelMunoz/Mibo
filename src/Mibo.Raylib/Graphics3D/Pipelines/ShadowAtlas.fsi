namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open System.Collections.Generic
open System.Numerics
open FSharp.NativeInterop
open FSharp.UMX
open Raylib_cs

// ------------------------------------------------------------------
// Shadow Atlas Types
// ------------------------------------------------------------------

/// <summary>Unique identifier for a shadow caster in the atlas.</summary>
[<Measure>]
type ShadowCasterId

/// <summary>Type of shadow caster determines projection and face count.</summary>
type ShadowCasterType =
  | Directional = 0
  | Point = 1
  | Spot = 2

/// <summary>Data for a single shadow caster in the atlas.</summary>
[<NoComparison>]
[<Struct>]
type ShadowCasterData = {
  /// <summary>Unique identifier for this caster.</summary>
  Id: int<ShadowCasterId>
  /// <summary>Type of light (directional, point, spot).</summary>
  Type: ShadowCasterType
  /// <summary>World-space position of the light (for point/spot).</summary>
  LightPosition: Vector3
  /// <summary>Direction the light shines (normalized).</summary>
  LightDirection: Vector3
  /// <summary>Target point for spot lights.</summary>
  LightTarget: Vector3
  /// <summary>Index of first atlas region (0-based).</summary>
  AtlasRegion: int
  /// <summary>Number of atlas regions used. Always 1 in the current implementation —
  /// point lights render a single downward-facing shadow map, not a 6-face cubemap.</summary>
  RegionCount: int
  /// <summary>Whether this caster is currently casting shadows.</summary>
  Enabled: bool
  /// <summary>Per-caster shadow bias override (None = use global).</summary>
  BiasOverride: float32 voption
  /// <summary>View-projection matrix for this caster (filled during shadow pass).</summary>
  mutable ViewProj: Matrix4x4
}

/// <summary>Strategy for determining the origin point of shadow maps.</summary>
/// <remarks>
/// The shadow origin determines where shadow maps are centered. This affects
/// which parts of the scene receive shadows and how shadows move with the camera.
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowOriginStrategy =
  /// <summary>Use the camera's target point as shadow origin. Good for third-person games.</summary>
  | CameraTarget
  /// <summary>Use world origin (0,0,0) as shadow origin. Good for fixed scenes.</summary>
  | SceneCenter
  /// <summary>Use a custom function to compute shadow origin from camera state.</summary>
  | Custom of (Camera3D -> Vector3)

/// <summary>Configuration for the shadow atlas system.</summary>
/// <remarks>
/// <para>
/// This configuration controls both the atlas texture layout and shadow rendering behavior.
/// Some fields (marked as "ForwardPbr-specific") are only used by the ForwardPbrPipeline
/// implementation. Other pipelines may ignore these fields or use different strategies.
/// </para>
/// </remarks>
[<NoComparison>]
[<Struct>]
type ShadowAtlasConfig = {
  /// <summary>Resolution of the atlas texture (square). Default 2048.</summary>
  Resolution: int
  /// <summary>Maximum number of shadow casters. Must be perfect square (4, 9, 16, 25, 36).</summary>
  MaxCasters: int

  /// <summary>
  /// Strategy for determining shadow map origin. Default: CameraTarget.
  /// </summary>
  /// <remarks>
  /// <b>ForwardPbr-specific:</b> Controls where directional light shadows are centered.
  /// CameraTarget works well for third-person games where the camera follows a player.
  /// SceneCenter works for fixed scenes. Use Custom for first-person or special cases.
  /// </remarks>
  OriginStrategy: ShadowOriginStrategy

  /// <summary>
  /// Distance to place directional light camera behind the shadow origin. Default: auto-derived.
  /// </summary>
  /// <remarks>
  /// <b>ForwardPbr-specific:</b> Larger values capture more of the scene but reduce shadow precision.
  /// When None, derived from camera far plane (far * 0.5). Typical range: 50-200 units.
  /// </remarks>
  DirectionalLightDistance: float32 voption

  /// <summary>
  /// Half-size of directional light orthographic projection. Default: auto-derived.
  /// </summary>
  /// <remarks>
  /// <b>ForwardPbr-specific:</b> Controls the coverage area of directional shadows.
  /// Larger values cast shadows over a wider area but reduce resolution.
  /// When None, derived from camera frustum at mid-distance. Typical range: 20-100 units.
  /// </remarks>
  DirectionalLightSize: float32 voption

  /// <summary>
  /// Grid snap size for shadow origin to reduce flickering. Default: 2.0.
  /// </summary>
  /// <remarks>
  /// <b>ForwardPbr-specific:</b> Snaps the shadow origin to a grid to prevent shadow shimmer
  /// as the camera moves. Larger values = more stable but less precise shadows.
  /// Set to 0 to disable snapping. Typical range: 1.0-5.0 units.
  /// </remarks>
  GridSnapSize: float32

  /// <summary>
  /// Maximum distance from the camera at which point/spot lights cast shadows. Default: 50.
  /// </summary>
  /// <remarks>
  /// <b>ForwardPbr-specific:</b> Lights beyond this distance are excluded from the shadow pass
  /// for performance. Increase for open-world or RTS games with large scenes; decrease for
  /// tighter, more shadow-dense scenes. Measured in world units (distance, not squared).
  /// </remarks>
  MaxShadowLightDistance: float32

  /// <summary>
  /// Fraction of the atlas the single directional caster occupies. Default: 0.5.
  /// </summary>
  /// <remarks>
  /// <para>
  /// The directional light is registered first (slot 0) and there is exactly one of it.
  /// With a non-zero ratio it gets a dedicated top region of the atlas sized
  /// <c>(Resolution × Resolution × ratio)</c> — e.g. 0.5 of an 8192² atlas is 8192×4096
  /// (~4K), instead of the <c>1/MaxCasters</c> tile the uniform grid would give it. This
  /// makes directional shadows high-resolution by default without the user tuning
  /// <c>MaxCasters</c> to their scene's light count.
  /// </para>
  /// <para>
  /// Point/spot casters subdivide the remaining bottom strip <c>(Resolution × (1-ratio))</c>
  /// into a square grid based on their active count. <c>1.0</c> gives the directional light
  /// the whole atlas (directional-only scenes). <c>0.0</c> restores the legacy uniform grid
  /// (all casters share <c>1/MaxCasters</c> tiles — backward compatible).
  /// </para>
  /// </remarks>
  DirectionalAtlasRatio: float32
}

/// <summary>Global shadow bias configuration.</summary>
[<Struct>]
type ShadowBiasConfig = {
  /// <summary>Bias for directional light shadows. Default 0.0005.</summary>
  DirectionalBias: float32
  /// <summary>Bias for point light shadows. Default 0.01.</summary>
  PointBias: float32
  /// <summary>Bias for spot light shadows. Default 0.001.</summary>
  SpotBias: float32
  /// <summary>Slope-scale bias multiplier. Default 0.0005.</summary>
  SlopeScaleBias: float32
}

module ShadowAtlasConfig =
  val defaults: ShadowAtlasConfig

module ShadowBiasConfig =
  val defaults: ShadowBiasConfig

/// <summary>
/// Manages a texture atlas for multiple shadow maps.
/// Supports directional, point (cubemap), and spot light shadows.
/// </summary>
[<Sealed>]
type ShadowAtlas =
  new: config: ShadowAtlasConfig * biasConfig: ShadowBiasConfig -> ShadowAtlas
  /// <summary>Grid size (rows/columns) of the atlas.</summary>
  member GridSize: int
  /// <summary>Size of each region in pixels.</summary>
  member RegionSize: int
  /// <summary>The depth-only FBO for the atlas.</summary>
  member Fbo: RenderTexture2D
  /// <summary>Number of currently allocated casters.</summary>
  member Count: int

  /// <summary>Get all active casters (for iteration).</summary>
  member Casters:
    Dictionary<int<ShadowCasterId>, ShadowCasterData>.ValueCollection

  /// <summary>Get bias for a caster type, respecting per-caster override.</summary>
  member GetBias: caster: ShadowCasterData -> float32
  /// <summary>
  /// Creates the atlas FBO and depth texture.
  /// Must be called during pipeline initialization.
  /// </summary>
  member Initialize: unit -> unit
  /// <summary>
  /// Destroys the atlas FBO and releases resources.
  /// Must be called during pipeline shutdown.
  /// </summary>
  member Shutdown: unit -> unit
  /// <summary>Clear all casters and reset slot allocator. Call at start of each frame.</summary>
  member Clear: unit -> unit

  /// <summary>
  /// Register a new shadow caster and allocate atlas regions.
  /// Returns the caster ID, or ValueNone if the atlas is full.
  /// </summary>
  member AddCaster:
    casterType: ShadowCasterType *
    lightPosition: Vector3 *
    lightDirection: Vector3 *
    lightTarget: Vector3 *
    enabled: bool *
    biasOverride: float32 voption ->
      int<ShadowCasterId> voption

  /// <summary>Remove a shadow caster and free its atlas regions.</summary>
  member RemoveCaster: id: int<ShadowCasterId> -> unit

  /// <summary>Update a shadow caster's properties.</summary>
  member UpdateCaster:
    id: int<ShadowCasterId> *
    ?lightPosition: Vector3 *
    ?lightDirection: Vector3 *
    ?lightTarget: Vector3 *
    ?enabled: bool *
    ?biasOverride: float32 voption ->
      unit

  /// <summary>Get UV offset/scale for a region index.</summary>
  member GetUVOffsetScale: regionIndex: int -> Vector4
  /// <summary>Set the view-projection matrix for a specific atlas region.</summary>
  member SetRegionViewProj: regionIndex: int * vp: Matrix4x4 -> unit
  /// <summary>Set the view-projection matrix for a single-region caster.</summary>
  member SetCasterViewProj: id: int<ShadowCasterId> * vp: Matrix4x4 -> unit
  /// <summary>Get viewport rectangle for a region index.</summary>
  member GetRegionViewport: regionIndex: int -> unit
  /// <summary>Get scissor rectangle for a region index.</summary>
  member GetRegionScissor: regionIndex: int -> unit
  /// <summary>Clear a specific region in the atlas.</summary>
  member ClearRegion: regionIndex: int -> unit
  /// <summary>
  /// Prepare uniform arrays for upload to shader.
  /// Call each frame before rendering.
  /// </summary>
  member PrepareUniforms: unit -> unit
  /// <summary>Get prepared uniform arrays (call after PrepareUniforms).</summary>
  member ViewProjs: Matrix4x4 array
  member UVOffsets: Vector4 array
  member LightPositions: Vector3 array
  member Biases: float32 array
  member CasterTypes: int array
  /// <summary>Get the number of active caster regions (computed by PrepareUniforms).</summary>
  member ActiveCasterCount: int
