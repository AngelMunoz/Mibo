namespace Mibo.Elmish.Graphics3D.Pipelines

open System.Numerics
open FSharp.NativeInterop
open Raylib_cs
open Mibo.Elmish
open Mibo.Elmish.Graphics3D

/// <summary>Shader-agnostic scene-data upload: resolves uniform names on any <see cref="T:Raylib_cs.Shader"/>.</summary>
/// <remarks>
/// <para>
/// <b>What is uploaded</b> (when the uniform is present on the target shader; absent locations are
/// skipped — raylib returns -1 from <c>GetShaderLocation</c>): matrices
/// (<c>matModel</c>/<c>viewProj</c>/<c>normalMatrix</c>/<c>cameraPos</c>), material
/// (<c>albedoColor</c>, <c>texture0..4</c>, <c>roughness</c>/<c>metallic</c>/<c>emissionColor</c>/
/// <c>opacity</c>/<c>tiling</c>/<c>useNormalMap</c>), lights (ambient + 1 directional + N point +
/// M spot, including per-light shadow indices), shadows (the atlas + <c>shadowViewProjs[]</c>/
/// <c>shadowUVOffsets[]</c>/<c>shadowBiases[]</c>/<c>dirLightCastsShadows</c>, when the frame has a
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowResult"/>), and bones
/// (<c>boneMatrices</c>, only when supplied).
/// </para>
/// <para>
/// <b>Shadows are opt-in by declaration.</b> A user shader that wants shadow sampling declares the
/// shadow uniforms (<c>shadowViewProjs[]</c>, <c>shadowUVOffsets[]</c>, <c>shadowBiases[]</c>,
/// <c>dirLightCastsShadows</c>, <c>pointLightShadowIdx[]</c>, <c>spotLightShadowIdx[]</c>) and a
/// <c>shadowAtlas</c> sampler; when the frame's shadow pass produced an atlas, those uniforms are
/// uploaded by name and the atlas is bound to sampler slot 15. A shader that declares none of them
/// renders unshadowed — no cost, no sampling. When the frame has no shadow-casting light,
/// <c>dirLightCastsShadows</c> is set to 0 and nothing else shadow-related is uploaded.
/// </para>
/// </remarks>
module SceneUpload =
  /// <summary>
  /// Uploads the full scene-data contract to <paramref name="shader"/> by resolving each uniform
  /// by name. Absent uniforms are skipped (raylib returns -1). Uploads matrices (matModel/viewProj/
  /// normalMatrix/cameraPos), the <c>time</c> animation clock, material (albedoColor, maps, roughness/
  /// metallic/emissionColor/opacity/tiling/useNormalMap), lights (ambient + 1 directional + N point +
  /// M spot), shadows (when a ShadowResult is present), and bones (boneMatrices, only when
  /// <paramref name="bones"/> is ValueSome).
  /// </summary>
  /// <param name="shader">The target shader (user-owned).</param>
  /// <param name="view">Active camera view matrix.</param>
  /// <param name="projection">Active camera projection matrix.</param>
  /// <param name="cameraPos">Active camera world position.</param>
  /// <param name="world">The draw's world/model matrix.</param>
  /// <param name="normalMatrix">transpose(inverse(world)).</param>
  /// <param name="lights">The frame's accumulated lights.</param>
  /// <param name="shadows">The frame's shadow pass output (ValueNone when no shadow-casting light).</param>
  /// <param name="bones">Bone palette (ValueSome for skinned draws; ValueNone otherwise), in plain System.Numerics row-major layout (<c>bones[i] = InverseBindPose[i] * pose[i]</c>) — transposed to the raylib-native layout at upload here.</param>
  /// <param name="material">The draw's material.</param>
  /// <param name="time">Total elapsed game time, in seconds — the <c>time</c> uniform for animated shaders.</param>
  val uploadToShader:
    shader: Shader *
    view: Matrix4x4 *
    projection: Matrix4x4 *
    cameraPos: Vector3 *
    world: Matrix4x4 *
    normalMatrix: Matrix4x4 *
    lights: LightBuffers *
    shadows: ShadowResult voption *
    bones: Matrix4x4 array voption *
    material: Material3D *
    time: float32 ->
      unit
