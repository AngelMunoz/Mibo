namespace Mibo.Elmish.Graphics3D.Pipelines

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics3D

/// <summary>Effect-agnostic scene-data upload: resolves uniform names on any <see cref="T:Microsoft.Xna.Framework.Graphics.Effect"/>.</summary>
/// <remarks>
/// <para>
/// <b>What is uploaded</b> (when the uniform is present on the target effect; absent uniforms are
/// skipped — MonoGame returns null from <c>Parameters["name"]</c>): matrices
/// (<c>matModel</c>/<c>viewProj</c>/<c>normalMatrix</c>/<c>cameraPos</c>), material
/// (<c>albedoColor</c>, <c>texture0..4</c>, <c>roughness</c>/<c>metallic</c>/<c>emissionColor</c>/
/// <c>opacity</c>/<c>tiling</c>/<c>useNormalMap</c>), lights (ambient + 1 directional + N point +
/// M spot, including per-light shadow indices), shadows (the atlas + <c>shadowViewProjs</c>/
/// <c>shadowUVOffsets</c>/<c>shadowTexelSize</c>/<c>dirLightCastsShadows</c>, when the frame has a
/// <see cref="T:Mibo.Elmish.Graphics3D.Pipelines.ShadowResult"/>), and bones
/// (<c>boneMatrices[128]</c>, only when supplied). Array uniforms declared with fewer slots
/// than the framework maximums receive only their declared prefix — uploads are clamped
/// to the parameter's element count rather than throwing, and the point/spot light count
/// uniforms are clamped to the declared array slots as well.
/// </para>
/// <para>
/// <b>Shadows are opt-in by declaration.</b> A user effect that wants shadow sampling declares the
/// shadow uniforms (<c>shadowViewProjs</c>, <c>shadowUVOffsets</c>, <c>shadowTexelSize</c>,
/// <c>shadowBiases</c>, <c>dirLightCastsShadows</c>, <c>pointLightShadowIdx</c>,
/// <c>spotLightShadowIdx</c>) and a
/// <c>shadowAtlas</c> sampler (declared as <c>sampler2D shadowAtlas : register(s5)</c>); when the
/// frame's shadow pass produced an atlas, those uniforms are uploaded by name and the atlas is bound
/// to the sampler at slot 5 (PointClamp). An effect that declares none of them renders unshadowed —
/// no cost, no sampling. When the frame has no shadow-casting light,
/// <c>dirLightCastsShadows</c> is set to 0 and nothing else shadow-related is uploaded.
/// </para>
/// </remarks>
module SceneUpload =
  /// <summary>
  /// Uploads the full scene-data contract to <paramref name="effect"/> by resolving each
  /// uniform by name. Absent uniforms are skipped (MonoGame returns null). Uploads:
  /// matrices (matModel/viewProj/normalMatrix/cameraPos), the <c>time</c> animation clock,
  /// material (albedoColor, maps texture0..4, roughness/metallic/emissionColor/opacity/tiling/useNormalMap/useEmissionMap),
  /// lights (ambient + 1 directional + N point + M spot), shadows (when a ShadowResult is present),
  /// and bones (boneMatrices[128], only when <paramref name="bones"/> is ValueSome).
  /// </summary>
  /// <param name="effect">The target effect (user-owned; its <c>CurrentTechnique</c> is selected by the caller).</param>
  /// <param name="view">Active camera view matrix.</param>
  /// <param name="projection">Active camera projection matrix.</param>
  /// <param name="cameraPos">Active camera world position.</param>
  /// <param name="world">The draw's world/model matrix.</param>
  /// <param name="normalMatrix">transpose(inverse(world)).</param>
  /// <param name="lights">The frame's accumulated lights.</param>
  /// <param name="bones">Bone palette (ValueSome for skinned draws; ValueNone otherwise).</param>
  /// <param name="material">The draw's material.</param>
  /// <param name="time">Total elapsed game time, in seconds — the <c>time</c> uniform for animated shaders.</param>
  val uploadToEffect:
    gd: GraphicsDevice *
    effect: Effect *
    view: Matrix *
    projection: Matrix *
    cameraPos: Vector3 *
    world: Matrix *
    normalMatrix: Matrix *
    lights: LightBuffers *
    shadows: ShadowResult voption *
    bones: Matrix array voption *
    material: Material3D *
    time: float32 ->
      unit
