namespace Mibo.Elmish.Graphics2D.Lighting

open System
open System.Collections.Generic
open System.Numerics
open FSharp.NativeInterop
open Raylib_cs

/// <summary>
/// User-owned mutable context that collects lighting state each frame and
/// uploads it to the GPU when lit sprites render. Shadows use analytic
/// Signed Distance Field (SDF) raymarching in the pixel shader.
/// </summary>
/// <remarks>
/// <para>
/// Create one in <c>init</c>, store it in your model, call <c>Reset()</c> at the start
/// of each frame's view, then accumulate lights via <c>LightCommands.setAmbient</c>,
/// <c>addDirectionalLight</c>, <c>addPointLight</c>, <c>addOccluder</c>,
/// and draw lit sprites via <c>LightCommands.litSprite</c>.
/// </para>
/// <para>
/// Occluder line segments are uploaded as a uniform array to the GPU each frame.
/// Shadow quality is controlled by the <c>softness</c> and <c>maxShadowDistance</c>
/// parameters. SDF sphere tracing in the pixel shader produces physically-plausible
/// soft shadows with configurable penumbra — no shadow atlas or extra render
/// passes required.
/// </para>
/// <para>
/// Internally manages two shader programs: one for standard lit sprites and one for
/// normal-mapped lit sprites. The renderer switches between them via
/// <c>BeginShaderMode</c>, which is the correct way to change shader state in
/// raylib's batch system.
/// </para>
/// </remarks>
/// <param name="litShader">The lit-sprite shader. If not provided, loads the built-in shader.</param>
/// <param name="litNormalMapShader">
/// The normal-mapped lit-sprite shader variant. If not provided, loads the built-in
/// normal-map shader. Must share the same uniform layout as <paramref name="litShader"/>
/// (minus the <c>useNormalMap</c> uniform, which is hardcoded to 1).
/// </param>
/// <param name="maxDirLights">Maximum directional lights the shader supports. Must match MAX_DIR_LIGHTS.</param>
/// <param name="maxPointLights">Maximum point lights the shader supports. Must match MAX_POINT_LIGHTS.</param>
/// <param name="maxOccluders">Maximum occluder segments uploaded per frame. Must match MAX_OCCLUDERS in the shader. Default 128.</param>
/// <param name="softness">Shadow penumbra softness. 0.0 = hard shadows, 0.05 = soft, 0.2 = very soft. Default 0.05.</param>
/// <param name="maxShadowDistance">Maximum raymarch distance for directional light shadows. Default 5000.0.</param>
type LightContext2D =
  new:
    ?litShader: Shader *
    ?litNormalMapShader: Shader *
    ?maxDirLights: int *
    ?maxPointLights: int *
    ?maxOccluders: int *
    ?softness: float32 *
    ?maxShadowDistance: float32 ->
      LightContext2D

  /// <summary>Whether the lit shader is currently active via BeginShaderMode. Managed by commands.</summary>
  member ShaderActive: bool with get, set
  /// <summary>Whether light uniforms need to be re-uploaded to the GPU.</summary>
  member UniformsDirty: bool with get, set
  /// <summary>Whether shadow raymarching is enabled for this context. Default true.</summary>
  member ShadowsEnabled: bool with get, set
  /// <summary>Ensures uniform locations are cached. Call before accessing Loc* members.</summary>
  member EnsureLocationsCached: unit -> unit
  /// <summary>Clears accumulated lights, occluders, and resets ambient to black. Call at the start of each frame's view.</summary>
  member Reset: unit -> unit
  /// <summary>Current ambient light color.</summary>
  member Ambient: Color with get, set
  /// <summary>Directional lights accumulated this frame.</summary>
  member DirLights: ResizeArray<DirectionalLight2D>
  /// <summary>Point lights accumulated this frame.</summary>
  member PointLights: ResizeArray<PointLight2D>
  /// <summary>Occluder segments accumulated this frame.</summary>
  member Occluders: ResizeArray<Occluder2D>
  /// <summary>The standard lit-sprite shader (no normal map). Use with sprites that have no normal map.</summary>
  member Shader: Shader
  /// <summary>The normal-mapped lit-sprite shader. Use with sprites that have a normal map.</summary>
  member NormalMapShader: Shader
  /// <summary>Uniform location for the normalMap sampler in the normal-map shader.</summary>
  member LocNormalMap: int
  /// <summary>
  /// Uploads all accumulated light data, occluder segments, and shadow
  /// parameters to the GPU for <b>both</b> shader variants. Call once per
  /// frame when <see cref="UniformsDirty"/> is true.
  /// </summary>
  member UploadUniforms: unit -> unit
  interface IDisposable
