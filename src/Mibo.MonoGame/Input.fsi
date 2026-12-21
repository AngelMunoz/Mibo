namespace Mibo.Input

open System
open System.Numerics
open Microsoft.Xna.Framework.Input
open Microsoft.Xna.Framework.Input.Touch
open Mibo.Elmish

/// <summary>Functions for translating between MonoGame's <c>Keys</c> and Mibo's backend-neutral <see cref="T:Mibo.Input.KeyCode"/>.</summary>
module KeyCode =
  /// <summary>Maps a MonoGame <c>Keys</c> to the backend-neutral <see cref="T:Mibo.Input.KeyCode"/>.
  /// Returns <see cref="F:Mibo.Input.KeyCode.Unknown"/> for any key with no logical equivalent.</summary>
  val ofMonoGameKey: k: Keys -> KeyCode
  /// <summary>Maps a backend-neutral <see cref="T:Mibo.Input.KeyCode"/> back to a MonoGame <c>Keys</c>.
  /// Returns <c>Keys.None</c> for <see cref="F:Mibo.Input.KeyCode.Unknown"/> and for codes with no MG equivalent.</summary>
  val toMonoGameKey: k: KeyCode -> Keys

/// <summary>Functions for translating between MonoGame's <c>Buttons</c> and Mibo's backend-neutral <see cref="T:Mibo.Input.GamepadButtonCode"/>.</summary>
module GamepadButtonCode =
  /// <summary>Maps a MonoGame <c>Buttons</c> to the backend-neutral <see cref="T:Mibo.Input.GamepadButtonCode"/>.
  /// Returns <see cref="F:Mibo.Input.GamepadButtonCode.Unknown"/> for any button with no logical equivalent.</summary>
  /// <remarks>
  /// MonoGame's <c>Buttons</c> uses an Xbox layout: <c>A</c>/<c>B</c>/<c>X</c>/<c>Y</c> for face buttons,
  /// <c>LeftShoulder</c>/<c>RightShoulder</c> for bumpers, <c>LeftTrigger</c>/<c>RightTrigger</c> for triggers.
  /// We map to the abstract <c>FaceUp</c>/<c>FaceRight</c>/<c>FaceDown</c>/<c>FaceLeft</c> (Xbox: Y/B/A/X).
  /// </remarks>
  val ofMonoGameButton: b: Buttons -> GamepadButtonCode
  /// <summary>Maps a backend-neutral <see cref="T:Mibo.Input.GamepadButtonCode"/> back to a MonoGame <c>Buttons</c>.
  /// Returns <c>Buttons.None</c> for <see cref="F:Mibo.Input.GamepadButtonCode.Unknown"/>.</summary>
  val toMonoGameButton: b: GamepadButtonCode -> Buttons

[<Struct>]
type internal MouseCaptureStepArgs = {
  CurrX: int
  CurrY: int
  PrevX: int
  PrevY: int
  Width: int
  Height: int
  IsCapturedActive: bool
  NeedsReset: bool
}

[<Struct>]
type internal MouseCaptureStep = {
  DeltaX: int
  DeltaY: int
  ReportedX: int
  ReportedY: int
  NewPrevX: int
  NewPrevY: int
  ShouldRecenter: bool
  CenterX: int
  CenterY: int
  NextNeedsReset: bool
}

module internal InputPolling =
  val resolveMouseStep: args: MouseCaptureStepArgs -> MouseCaptureStep

module Input =
  val internal create: game: Microsoft.Xna.Framework.Game -> IInput
