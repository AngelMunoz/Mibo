namespace Mibo.Elmish.Graphics3D.Pipelines

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics3D

/// <summary>Matrix uniforms: model, view-projection, normal, camera position, and the
/// skinning bone palette (B12). Bones is null on the non-skinned techniques — uploaded
/// only when present.</summary>
[<NoComparison>]
[<Struct>]
type internal MatrixUniforms = {
  MatModel: EffectParameter
  ViewProj: EffectParameter
  NormalMatrix: EffectParameter
  CameraPos: EffectParameter
  // Skinning (B12 Skinned technique): bone palette. null on the non-skinned
  // techniques is harmless — the animated-model path uploads only when present.
  Bones: EffectParameter
  // Skinned + instanced (SkinnedInstanced techniques): the RGBA32F bone-palette
  // texture + its texel dimensions. null on the OpenGL effect (the techniques are
  // compiled out there) — the null-safe setters no-op.
  PaletteTex: EffectParameter
  PaletteTexSize: EffectParameter
  // Grouped-uniform skinned + instanced (SkinnedInstancedGrouped techniques — the
  // DX12 fallback): one group of bone palettes as a constant array. The bone stride
  // arrives pre-multiplied in the instance PaletteOffset (a groupBoneCount uniform
  // does not survive DX12 mgfx reflection). null on the OpenGL effect; unused on
  // DX11/Vulkan.
  BonePaletteGroup: EffectParameter
}

/// <summary>Material uniforms: scalar/color PBR factors + the 5 sampler textures.
/// MonoGame binds sampler textures from the effect's own parameters at Apply() time
/// (NOT from gd.Textures[]), so the texture maps live here as EffectParameter handles.</summary>
[<NoComparison>]
[<Struct>]
type internal MaterialUniforms = {
  AlbedoColor: EffectParameter
  Roughness: EffectParameter
  Metallic: EffectParameter
  EmissionColor: EffectParameter
  Opacity: EffectParameter
  Tiling: EffectParameter
  UseNormalMap: EffectParameter
  UseEmissionMap: EffectParameter
  // Texture maps — EffectParameter (not gd.Textures[]) because EffectPass.Apply clobbers
  // gd.Textures[i] from the effect's own params (see ForwardPbr.fx sampler binding).
  AlbedoMapTex: EffectParameter
  RoughnessMapTex: EffectParameter
  NormalMapTex: EffectParameter
  MetallicMapTex: EffectParameter
  EmissionMapTex: EffectParameter
}

/// <summary>Ambient light uniforms (single slot).</summary>
[<NoComparison>]
[<Struct>]
type internal AmbientUniforms = {
  Color: EffectParameter
  Intensity: EffectParameter
}

/// <summary>Directional light uniforms (single slot).</summary>
[<NoComparison>]
[<Struct>]
type internal DirLightUniforms = {
  Dir: EffectParameter
  Color: EffectParameter
  Intensity: EffectParameter
}

/// <summary>Point light uniforms (array params; null if MAX_POINT_LIGHTS sized out).</summary>
[<NoComparison>]
[<Struct>]
type internal PointLightUniforms = {
  Count: EffectParameter
  Pos: EffectParameter
  Color: EffectParameter
  Intensity: EffectParameter
  Radius: EffectParameter
  Falloff: EffectParameter
  // Per-light shadow atlas slot (-1 = no shadow). Read by the PBR sampler.
  ShadowIdx: EffectParameter
}

/// <summary>Spot light uniforms (array params; null if MAX_SPOT_LIGHTS sized out).</summary>
[<NoComparison>]
[<Struct>]
type internal SpotLightUniforms = {
  Count: EffectParameter
  Pos: EffectParameter
  Dir: EffectParameter
  Color: EffectParameter
  Intensity: EffectParameter
  Radius: EffectParameter
  InnerCutoff: EffectParameter
  OuterCutoff: EffectParameter
  // Per-light shadow atlas slot (-1 = no shadow). Read by the PBR sampler.
  ShadowIdx: EffectParameter
}

/// <summary>Shadow sampling uniforms (B10 directional; B11 multi-caster + per-light index).</summary>
[<NoComparison>]
[<Struct>]
type internal ShadowUniforms = {
  DirLightCastsShadows: EffectParameter
  ShadowViewProjs: EffectParameter
  ShadowUVOffsets: EffectParameter
  ShadowTexelSize: EffectParameter
  ShadowAtlasTex: EffectParameter
  ShadowBiases: EffectParameter
}

/// <summary>
/// Composite of the cached PBR effect uniform handles, grouped by semantic concern. Built once on
/// load via <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrUniforms.build"/>. The sub-records are
/// the decomposition of the former flat 40-field struct; each group is uploaded by its own helper
/// (<see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrUniforms.uploadMaterial"/>,
/// <see cref="M:Mibo.Elmish.Graphics3D.Pipelines.PbrUniforms.uploadLights"/>, etc.).
/// </summary>
/// <remarks>Internal — pipeline implementation detail (mirrors the raylib backend's
/// <c>internal ShaderLocations</c>); the public surface is the pipeline type itself.</remarks>
[<NoComparison>]
[<Struct>]
type internal PbrEffectParams = {
  Matrix: MatrixUniforms
  Material: MaterialUniforms
  Ambient: AmbientUniforms
  DirLight: DirLightUniforms
  PointLights: PointLightUniforms
  SpotLights: SpotLightUniforms
  Shadow: ShadowUniforms
}

/// <summary>Builds the PBR effect uniform handles, grouped by semantic concern, once after load.</summary>
module internal PbrUniforms =
  /// <summary>Resolves all PBR effect parameter handles once after load.</summary>
  val build: e: Effect -> PbrEffectParams
  val inline setVec2: p: EffectParameter -> v: Vector2 -> unit
  val inline setVec3: p: EffectParameter -> v: Vector3 -> unit
  val inline setVec4: p: EffectParameter -> v: Vector4 -> unit
  val inline setFloat: p: EffectParameter -> v: float32 -> unit
  val inline setInt: p: EffectParameter -> v: int -> unit
  val inline setMatrix: p: EffectParameter -> m: Matrix -> unit
  val inline setTexture: p: EffectParameter -> t: Texture2D -> unit
  val inline setVec3Array: p: EffectParameter -> v: Vector3 array -> unit
  val inline setFloatArray: p: EffectParameter -> v: float32 array -> unit
  val inline setIntArray: p: EffectParameter -> v: int array -> unit
  val inline setMatrixArray: p: EffectParameter -> v: Matrix array -> unit
  val inline setVec4Array: p: EffectParameter -> v: Vector4 array -> unit
  val inline setVec4Element: p: EffectParameter -> i: int -> v: Vector4 -> unit
  val inline setFloatElement: p: EffectParameter -> i: int -> v: float32 -> unit
  /// <summary>Converts an XNA <see cref="T:Microsoft.Xna.Framework.Color"/> to a normalized <see cref="T:Microsoft.Xna.Framework.Vector4"/>.</summary>
  val inline colorToVec4: c: Color -> Vector4

  /// <summary>
  /// Uploads the frame's accumulated lights (ambient + 1 directional + N point + M spot) to the
  /// PBR effect. Point/spot arrays upload only the active count; the shader early-outs via
  /// <c>*Count</c>. <paramref name="pointShadowIdx"/>/<paramref name="spotShadowIdx"/> carry the
  /// per-light shadow atlas slots (computed by the shadow pass; -1 = no shadow).
  /// </summary>
  val uploadLights:
    p: inref<PbrEffectParams> *
    lights: LightBuffers *
    pointShadowIdx: int array *
    spotShadowIdx: int array ->
      unit

  /// <summary>
  /// Uploads material scalars/colors. Callers gate this on a <c>MaterialKey</c> change to avoid
  /// re-uploading when consecutive draws share a material. The per-draw <c>normalMatrix</c> is NOT
  /// uploaded here — it depends on the transform, not the material, and is set unconditionally per draw.
  /// </summary>
  val uploadMaterial: p: inref<PbrEffectParams> * mat: inref<Material3D> -> unit

  /// <summary>
  /// Binds a material's 5 texture maps to the PBR effect's texture0..4 parameters. MonoGame's
  /// <see cref="M:Microsoft.Xna.Framework.Graphics.EffectPass.Apply"/> pulls sampler textures from the
  /// effect's own parameters (EffectPass.SetShaderSamplers), NOT from <c>gd.Textures[]</c> — so the
  /// textures MUST be set here via the EffectParameter, or Apply() clobbers them to null and PBR
  /// draws sample nothing (black). <paramref name="white"/> is the 1×1 white fallback bound for any
  /// absent map so textureless materials (e.g. <c>Material3D.colored</c>) sample white instead of black.
  /// </summary>
  val bindTextures:
    p: inref<PbrEffectParams> * mat: inref<Material3D> * white: Texture2D ->
      unit
