namespace Mibo

/// <summary>
/// A 32-bit RGBA color (8 bits per channel). Backend-neutral — converts to
/// raylib <c>Color</c> or MonoGame <c>Color</c> at the boundary. Structural
/// equality and comparison are provided automatically by the F# record.
/// </summary>
[<Struct>]
type Color = {
  /// <summary>Red channel (0-255).</summary>
  R: byte
  /// <summary>Green channel (0-255).</summary>
  G: byte
  /// <summary>Blue channel (0-255).</summary>
  B: byte
  /// <summary>Alpha channel (0-255).</summary>
  A: byte
}

/// <summary>Convenience constructors and conversions for <see cref="T:Mibo.Color"/>.</summary>
module Color =
  /// <summary>Create a color from RGBA byte values.</summary>
  val inline create: r: byte -> g: byte -> b: byte -> a: byte -> Color
  /// <summary>Create an opaque color from RGB byte values (alpha = 255).</summary>
  val inline rgb: r: byte -> g: byte -> b: byte -> Color
  /// <summary>White (255, 255, 255, 255).</summary>
  val White: Color
  /// <summary>Black (0, 0, 0, 255).</summary>
  val Black: Color
  /// <summary>Red (255, 0, 0, 255).</summary>
  val Red: Color
  /// <summary>Green (0, 255, 0, 255).</summary>
  val Green: Color
  /// <summary>Blue (0, 0, 255, 255).</summary>
  val Blue: Color
  /// <summary>Transparent (0, 0, 0, 0).</summary>
  val Transparent: Color
  /// <summary>Convert a color to a normalized Vector3 (RGB in [0,1], alpha dropped).</summary>
  val inline toVector3: c: Color -> System.Numerics.Vector3
  /// <summary>Convert a color to a normalized Vector4 (RGBA in [0,1]).</summary>
  val inline toVector4: c: Color -> System.Numerics.Vector4
