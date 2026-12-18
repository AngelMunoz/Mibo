namespace Mibo.Elmish.Graphics3D.Pipelines

open System
open System.Collections.Generic
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish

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
  /// <summary>Number of atlas regions used (1 for directional/spot; point uses 1 in B11).</summary>
  RegionCount: int
  /// <summary>Whether this caster is currently casting shadows.</summary>
  Enabled: bool
  /// <summary>Per-caster shadow bias override (None = use global).</summary>
  BiasOverride: float32 voption
  /// <summary>View-projection matrix for this caster (filled during shadow pass).</summary>
  mutable ViewProj: Matrix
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
/// Some fields are only used by the forward pipeline implementation. Other pipelines may
/// ignore these fields or use different strategies.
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
  /// Controls where directional light shadows are centered. CameraTarget works well for
  /// third-person games where the camera follows a player. SceneCenter works for fixed
  /// scenes. Use Custom for first-person or special cases.
  /// </remarks>
  OriginStrategy: ShadowOriginStrategy

  /// <summary>
  /// Distance to place directional light camera behind the shadow origin. Default: 100.
  /// </summary>
  /// <remarks>
  /// Larger values capture more of the scene but reduce shadow precision.
  /// Typical range: 50-200 units.
  /// </remarks>
  DirectionalLightDistance: float32 voption

  /// <summary>
  /// Full height of the directional light's orthographic projection, in world units.
  /// Default: 50.
  /// </summary>
  /// <remarks>
  /// Controls the coverage area of directional shadows. Larger values cast shadows over
  /// a wider area but reduce resolution. Typical range: 20-100 units. Matches the raylib
  /// backend's interpretation (ortho <c>FovY</c> semantics): the same value gives the
  /// same coverage and texel density on both backends.
  /// </remarks>
  DirectionalLightSize: float32 voption

  /// <summary>
  /// Fixed world-space Y for the directional shadow frustum origin. Default: 0.
  /// </summary>
  /// <remarks>
  /// Locking the shadow origin's Y prevents the shadow frustum from sliding vertically
  /// when the camera target moves up/down (e.g., the player jumps). Override this if your
  /// scene's ground level is not at Y=0.
  /// </remarks>
  DirectionalOriginY: float32

  /// <summary>
  /// Grid snap size for shadow origin to reduce flickering. Default: 2.0.
  /// </summary>
  /// <remarks>
  /// Snaps the shadow origin to a grid to prevent shadow shimmer as the camera moves.
  /// Larger values = more stable but less precise shadows. Set to 0 to disable snapping.
  /// Typical range: 1.0-5.0 units.
  /// </remarks>
  GridSnapSize: float32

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
/// <remarks>
/// <b>MonoGame-specific:</b> <c>SlopeScaleBias</c> maps to
/// <see cref="P:Microsoft.Xna.Framework.Graphics.RasterizerState.SlopeScaleDepthBias"/>
/// (native polygon-offset on both DX11 and OpenGL — replaces raylib's GLSL
/// <c>dFdx</c>/<c>dFdy</c> shader math, which has no SM3.0 equivalent).
/// The per-type bias maps to <see cref="P:Microsoft.Xna.Framework.Graphics.RasterizerState.DepthBias"/>.
/// </remarks>
[<Struct>]
type ShadowBiasConfig = {
  /// <summary>Bias for directional light shadows. Default 0.002.</summary>
  DirectionalBias: float32
  /// <summary>Bias for point light shadows. Default 0.01.</summary>
  PointBias: float32
  /// <summary>Bias for spot light shadows. Default 0.001.</summary>
  SpotBias: float32
  /// <summary>Slope-scale bias multiplier (native RasterizerState). Default 0.0005.</summary>
  SlopeScaleBias: float32
}

/// <summary>Convenience values for <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowAtlasConfig"/>.</summary>
module ShadowAtlasConfig =
  /// <summary>Default atlas configuration: 2048² atlas, 16 casters (4×4 grid), camera-target origin, 2.0 grid snap, origin Y=0, directional region = half the atlas.</summary>
  val defaults: ShadowAtlasConfig

/// <summary>Convenience values for <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowBiasConfig"/>.</summary>
module ShadowBiasConfig =
  /// <summary>Default bias values for each light type.</summary>
  val defaults: ShadowBiasConfig

/// <summary>
/// Manages a texture atlas for multiple shadow maps. MonoGame port of the canonical
/// raylib <c>ShadowAtlas</c>.
/// </summary>
/// <remarks>
/// <para>
/// The atlas is a single square <see cref="T:Microsoft.Xna.Framework.Graphics.RenderTarget2D"/>
/// with <see cref="F:Microsoft.Xna.Framework.Graphics.SurfaceFormat.Single"/> (R32F) —
/// MonoGame cannot create a sampleable depth-only render target on either backend (depth
/// buffers are non-sampleable), so the shadow depth is written into the color attachment
/// via <c>DepthShadow.fx</c> (non-linear <c>position.z</c> to <c>.r</c>). The forward pass
/// samples it with a manual 3×3 PCF over point-sampled depth on every backend (hardware
/// comparison samplers don't apply to a color render target) — the same kernel the
/// raylib backend runs.
/// </para>
/// <para>
/// The render target is allocated lazily against the real <c>GraphicsDevice</c> on first
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.ShadowAtlas.EnsureResources"/> call (mirrors
/// the B5/B8 lazy-effect pattern) — <c>GraphicsDevice</c> is not available at pipeline
/// construction time.
/// </para>
/// </remarks>
[<Sealed>]
type ShadowAtlas =
  new: config: ShadowAtlasConfig * biasConfig: ShadowBiasConfig -> ShadowAtlas
  /// <summary>Grid size (rows/columns) of the atlas.</summary>
  member GridSize: int
  /// <summary>Size of each region in pixels.</summary>
  member RegionSize: int
  /// <summary>The shadow depth render target (R32F color attachment).</summary>
  member Fbo: RenderTarget2D
  /// <summary>Number of currently allocated casters.</summary>
  member Count: int

  /// <summary>Get all active casters (for iteration).</summary>
  member Casters:
    Dictionary<int<ShadowCasterId>, ShadowCasterData>.ValueCollection

  /// <summary>The atlas configuration.</summary>
  member Config: ShadowAtlasConfig
  /// <summary>The bias configuration.</summary>
  member BiasConfig: ShadowBiasConfig
  /// <summary>Get bias for a caster type, respecting per-caster override.</summary>
  member GetBias: caster: ShadowCasterData -> float32
  /// <summary>
  /// Lazily allocate the render target against the real <c>GraphicsDevice</c>.
  /// Called on first shadow pass (the device isn't available at construction).
  /// </summary>
  member EnsureResources: gd: GraphicsDevice -> unit
  /// <summary>
  /// Releases the render target. Called from <c>ForwardPipeline.Shutdown</c>.
  /// </summary>
  member Release: unit -> unit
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
  /// <summary>Get UV offset/scale for a region index (xy=offset, zw=scale).</summary>
  member GetUVOffsetScale: regionIndex: int -> Vector4
  /// <summary>Set the view-projection matrix for a specific atlas region.</summary>
  member SetRegionViewProj: regionIndex: int * vp: Matrix -> unit
  /// <summary>
  /// Get the view-projection matrix for a specific atlas region. Returns <c>Matrix.Identity</c>
  /// when the region has no VP set. Use this to read back a caster's VP —
  /// <c>ShadowCasterData.ViewProj</c> is a struct field that is NOT kept in sync with the
  /// region store (it stays <c>Identity</c> after <c>AddCaster</c>); the authoritative copy
  /// lives in the region dictionary.
  /// </summary>
  member GetRegionViewProj: regionIndex: int -> Matrix
  /// <summary>Get a <see cref="T:Microsoft.Xna.Framework.Graphics.Viewport"/> for a region index.</summary>
  member GetRegionViewport: regionIndex: int -> Viewport
  /// <summary>
  /// Prepare uniform arrays for upload to the forward shader. Call each frame before
  /// uploading shadow uniforms.
  /// </summary>
  member PrepareUniforms: unit -> unit
  /// <summary>Get prepared uniform arrays (call after PrepareUniforms).</summary>
  member ViewProjs: Matrix array
  member UVOffsets: Vector4 array
  member LightPositions: Vector3 array
  member Biases: float32 array
  member CasterTypes: int array
  /// <summary>Get the number of active caster regions (computed by PrepareUniforms).</summary>
  member ActiveCasterCount: int
