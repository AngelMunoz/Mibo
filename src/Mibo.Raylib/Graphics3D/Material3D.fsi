namespace Mibo.Elmish.Graphics3D

open System.Numerics
open Raylib_cs
open FSharp.NativeInterop

/// <summary>
/// Standard PBR material definition. Carries visual properties and texture maps,
/// but never a shader handle. The pipeline binds the appropriate shader.
/// </summary>
/// <remarks>
/// This is a struct designed for zero-allocation use in the render command hot path.
/// Texture maps are optional; when absent, the scalar/color values apply.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Material3D = {
  /// <summary>Base albedo color. Multiplied with albedo map if present.</summary>
  AlbedoColor: Color
  /// <summary>Optional albedo/diffuse texture map.</summary>
  AlbedoMap: Texture2D voption

  /// <summary>Perceptual roughness. 0 = mirror-like, 1 = fully diffuse.</summary>
  Roughness: float32
  /// <summary>Optional roughness texture map (typically stored in green channel).</summary>
  RoughnessMap: Texture2D voption

  /// <summary>Metallic factor. 0 = dielectric, 1 = fully metallic.</summary>
  Metallic: float32
  /// <summary>Optional metallic texture map (typically stored in blue channel).</summary>
  MetallicMap: Texture2D voption

  /// <summary>Optional normal map for surface detail.</summary>
  NormalMap: Texture2D voption

  /// <summary>Emissive color for self-illumination.</summary>
  EmissionColor: Color
  /// <summary>Optional emissive texture map.</summary>
  EmissionMap: Texture2D voption

  /// <summary>Opacity / alpha value. 1 = fully opaque, 0 = fully transparent.</summary>
  Opacity: float32

  /// <summary>UV tiling offset for texture coordinates.</summary>
  Tiling: Vector2
}

/// <summary>Convenience values and functions for <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/>.</summary>
module Material3D =
  /// <summary>
  /// A default opaque white material with no textures and mid-roughness.
  /// Suitable as a fallback when no material is specified.
  /// </summary>
  val defaults: Material3D
  /// <summary>Creates an unlit emissive material with the given color.</summary>
  val unlit: color: Color -> Material3D
  /// <summary>Creates a basic opaque material with a single albedo color.</summary>
  val colored: color: Color -> Material3D
  /// <summary>Creates a material with an albedo texture map.</summary>
  val withAlbedoMap: tex: Texture2D -> mat: Material3D -> Material3D
  /// <summary>Creates a material with a normal map.</summary>
  val withNormalMap: tex: Texture2D -> mat: Material3D -> Material3D
  /// <summary>Creates a material with a roughness map.</summary>
  val withRoughnessMap: tex: Texture2D -> mat: Material3D -> Material3D
  /// <summary>Creates a material with a metallic map.</summary>
  val withMetallicMap: tex: Texture2D -> mat: Material3D -> Material3D
  /// <summary>
  /// Converts a raylib <see cref="T:Raylib_cs.Material"/> to a <see cref="T:Mibo.Elmish.Graphics3D.Material3D"/>.
  /// Extracts texture maps and scalar values from the raylib material's map slots.
  /// Textures with ID 0 (invalid/unloaded) are treated as absent.
  /// </summary>
  val fromRaylibMaterial: mat: Material -> Material3D
