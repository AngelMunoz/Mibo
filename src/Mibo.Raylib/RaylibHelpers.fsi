namespace Mibo.Elmish

open System.Numerics
open System.Runtime.CompilerServices
open Raylib_cs

/// Extensions for raylib-cs wrapper types to provide idiomatic F# access.
[<Class>]
[<Extension>]
type RaylibExtensions =
  /// Convert a raylib-cs CBool wrapper to a native F# bool.
  [<Extension>]
  static member inline AsBool: c: CBool -> bool

module RaylibHelpers =
  val inline windowShouldClose: unit -> bool
  val inline getFrameTime: unit -> float32
  val inline isKeyDown: key: KeyboardKey -> bool
  val inline isKeyPressed: key: KeyboardKey -> bool

  val createCamera3D:
    position: Vector3 ->
    target: Vector3 ->
    up: Vector3 ->
    fovY: float32 ->
      Camera3D
