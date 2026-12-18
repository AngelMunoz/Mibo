namespace Mibo.Elmish.Graphics3D

open System.Numerics

/// <summary>Internal conversions between System.Numerics and Microsoft.Xna.Framework types.</summary>
/// <remarks>
/// Convert only at the Core↔backend boundary. Keep internal rendering code in XNA types end-to-end.
/// </remarks>
module internal Conversions =
  val inline toNumericsVector2: v: Microsoft.Xna.Framework.Vector2 -> Vector2
  val inline fromNumericsVector2: v: Vector2 -> Microsoft.Xna.Framework.Vector2
  val inline toNumericsVector3: v: Microsoft.Xna.Framework.Vector3 -> Vector3
  val inline fromNumericsVector3: v: Vector3 -> Microsoft.Xna.Framework.Vector3
  val inline toNumericsVector4: v: Microsoft.Xna.Framework.Vector4 -> Vector4
  val inline fromNumericsVector4: v: Vector4 -> Microsoft.Xna.Framework.Vector4
  val inline toNumericsMatrix: m: Microsoft.Xna.Framework.Matrix -> Matrix4x4
  val inline fromNumericsMatrix: m: Matrix4x4 -> Microsoft.Xna.Framework.Matrix

  val inline toNumericsQuaternion:
    q: Microsoft.Xna.Framework.Quaternion -> Quaternion

  val inline fromNumericsQuaternion:
    q: Quaternion -> Microsoft.Xna.Framework.Quaternion

  val inline toNumericsColor: c: Microsoft.Xna.Framework.Color -> Vector4
  val inline fromNumericsColor: v: Vector4 -> Microsoft.Xna.Framework.Color
