namespace Mibo

open System.Runtime.CompilerServices

/// <summary>Conversions between the backend-neutral <see cref="T:Mibo.Color"/> and raylib <c>Color</c>.</summary>
module RaylibColor =
  /// <summary>Convert a <see cref="T:Mibo.Color"/> to a raylib <c>Color</c>.</summary>
  val inline toRaylibColor: c: Color -> Raylib_cs.Color
  /// <summary>Convert a raylib <c>Color</c> to a <see cref="T:Mibo.Color"/>.</summary>
  val inline fromRaylibColor: c: Raylib_cs.Color -> Color

[<AutoOpen>]
module RaylibColorExtensions =
  type Color with
    /// <summary>Implicit conversion to raylib <c>Color</c>.</summary>
    static member op_Implicit: c: Color -> Raylib_cs.Color

  [<NoComparison>]
  type Raylib_cs.Color with
    /// <summary>Convert this raylib <c>Color</c> to a backend-neutral <see cref="T:Mibo.Color"/>.</summary>
    member ToMiboColor: unit -> Color
