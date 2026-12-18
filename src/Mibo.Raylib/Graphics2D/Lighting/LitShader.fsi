namespace Mibo.Elmish.Graphics2D.Lighting

open Raylib_cs

/// <summary>Embedded GLSL shaders for the built-in lit-sprite pipeline with SDF shadow raymarching.</summary>
module LitShader =
  val vertexSource: string
  val fragmentSource: string
  /// <summary>
  /// Fragment shader variant for normal-mapped sprites.
  /// Uses a 2D-compatible Half-Lambert lighting model where
  /// <c>NdotL = max(1.0 + dot(normal.xy, L), 0.0)</c>, so flat normals
  /// produce the same result as the non-NM shader while the normal map's
  /// XY perturbation adds directional variation.
  /// </summary>
  val fragmentSourceNormalMap: string
  /// <summary>Loads the built-in lit-sprite shader from embedded GLSL sources.</summary>
  val load: unit -> Shader
  /// <summary>Loads the normal-mapped lit-sprite shader from embedded GLSL sources.</summary>
  val loadNormalMap: unit -> Shader
