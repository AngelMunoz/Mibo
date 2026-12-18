namespace Mibo.Elmish.Graphics2D.Lighting

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish.Graphics2D
open Mibo.Elmish.Graphics2D.Lighting.ColorHelpers

/// <summary>
/// Central GPU-state holder for 2D lighting. Owns two compiled effects
/// (plain and normal-mapped) loaded from embedded <c>.mgfx</c> resources via
/// <see cref="T:Mibo.Elmish.Graphics2D.ShaderLoader"/>.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors the raylib <c>LightContext2D</c>. The context collects lights and
/// occluders each frame (via the <c>DirLights</c>/<c>PointLights</c>/<c>Occluders</c>
/// <c>ResizeArray</c>s), then uploads them as shader uniforms on the first lit
/// sprite draw. Uniforms are uploaded to <b>both</b> effects so the renderer
/// can switch between plain and normal-mapped per sprite without re-uploading.
/// </para>
/// <para>
/// The user is responsible for calling <c>Reset()</c> at the start of each
/// frame's view (the renderer does not call it).
/// </para>
/// </remarks>
type LightContext2D =
  new:
    gd: GraphicsDevice *
    ?litEffect: Effect *
    ?litNormalMapEffect: Effect *
    ?maxDirLights: int *
    ?maxPointLights: int *
    ?maxOccluders: int *
    ?softness: float32 *
    ?maxShadowDistance: float32 ->
      LightContext2D

  member ShaderActive: bool with get, set
  member UniformsDirty: bool with get, set
  member ShadowsEnabled: bool with get, set
  member Ambient: Color with get, set
  member DirLights: ResizeArray<DirectionalLight2D>
  member PointLights: ResizeArray<PointLight2D>
  member Occluders: ResizeArray<Occluder2D>
  member Effect: Effect
  member NormalMapEffect: Effect
  /// <summary>The normal-map effect's <c>normalMap</c> sampler parameter.</summary>
  member NormalMapParameter: EffectParameter
  /// <summary>Caches shader parameter locations for both effects (idempotent).</summary>
  member EnsureLocationsCached: unit -> unit
  /// <summary>Uploads all light/occluder uniforms to both effects.</summary>
  member UploadUniforms: unit -> unit
  /// <summary>
  /// Clears all lights, occluders, and resets state. Call at the start of each
  /// frame's view (the renderer does not call this).
  /// </summary>
  member Reset: unit -> unit
  interface IDisposable
