namespace Mibo

/// <summary>Conversions between the backend-neutral <see cref="T:Mibo.Color"/> and MonoGame <c>Color</c>.</summary>
module MonoGameColor =
  /// <summary>Convert a <see cref="T:Mibo.Color"/> to a MonoGame <c>Color</c>.</summary>
  val inline toMonoGameColor: c: Color -> Microsoft.Xna.Framework.Color
  /// <summary>Convert a MonoGame <c>Color</c> to a <see cref="T:Mibo.Color"/>.</summary>
  val inline fromMonoGameColor: c: Microsoft.Xna.Framework.Color -> Color

[<AutoOpen>]
module MonoGameColorExtensions =
  type Color with
    /// <summary>Implicit conversion to MonoGame <c>Color</c>.</summary>
    static member op_Implicit: c: Color -> Microsoft.Xna.Framework.Color

  [<NoComparison>]
  type Microsoft.Xna.Framework.Color with
    /// <summary>Convert this MonoGame <c>Color</c> to a backend-neutral <see cref="T:Mibo.Color"/>.</summary>
    member ToMiboColor: unit -> Color
