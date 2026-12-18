namespace Mibo.Input

open System
open System.Numerics
open Raylib_cs
open Mibo.Elmish

/// <summary>Functions for translating between raylib's <c>KeyboardKey</c> and Mibo's backend-neutral <c>KeyCode</c>.</summary>
module KeyCode =
  /// <summary>Maps a raylib <c>KeyboardKey</c> to the backend-neutral <see cref="T:Mibo.Input.KeyCode"/>.
  /// Returns <see cref="F:Mibo.Input.KeyCode.Unknown"/> for any raylib key with no logical equivalent.</summary>
  val ofRaylibKey: k: KeyboardKey -> KeyCode
  /// <summary>Maps a backend-neutral <see cref="T:Mibo.Input.KeyCode"/> back to raylib's <c>KeyboardKey</c>.
  /// Returns <c>KeyboardKey.Null</c> for <see cref="F:Mibo.Input.KeyCode.Unknown"/>.</summary>
  val toRaylibKey: k: KeyCode -> KeyboardKey

/// <summary>Functions for translating between raylib's <c>MouseButton</c> and Mibo's backend-neutral <c>MouseButtonCode</c>.</summary>
module MouseButtonCode =
  val ofRaylibButton: b: MouseButton -> MouseButtonCode
  val toRaylibButton: b: MouseButtonCode -> MouseButton

/// <summary>Functions for translating between raylib's <c>GamepadButton</c> and Mibo's backend-neutral <c>GamepadButtonCode</c>.</summary>
/// <remarks>
/// raylib's <c>GamepadButton</c> enum uses "left face" for the D-pad cluster and
/// "right face" for the action-button cluster (Xbox: Y/B/A/X). The Core codes
/// abstract that naming so backends with different conventions (e.g. MonoGame /
/// XNA) can map onto the same logical buttons.
/// </remarks>
module GamepadButtonCode =
  val ofRaylibButton: b: GamepadButton -> GamepadButtonCode
  val toRaylibButton: b: GamepadButtonCode -> GamepadButton

/// <summary>Functions for translating between raylib's <c>Gesture</c> and Mibo's backend-neutral <c>GestureKind</c>.</summary>
module GestureKind =
  val ofRaylibGesture: g: Gesture -> GestureKind
  val toRaylibGesture: g: GestureKind -> Gesture

module InputPolling =
  val pollKeyboard:
    pressedBuf: ResizeArray<KeyCode> ->
    releasedBuf: ResizeArray<KeyCode> ->
    trigger: (KeyboardDelta -> unit) ->
      unit

  val pollMouse:
    pressedBuf: ResizeArray<MouseButtonCode> ->
    releasedBuf: ResizeArray<MouseButtonCode> ->
    trigger: (MouseDelta -> unit) ->
      unit

  val pollTouch:
    prevTouchIds: ResizeArray<int> -> trigger: (TouchDelta -> unit) -> unit

  val pollGamepad:
    prevConnected: bool array ->
    pressedBuf: ResizeArray<GamepadButtonCode> ->
    releasedBuf: ResizeArray<GamepadButtonCode> ->
    triggerDelta: (GamepadDelta -> unit) ->
    triggerConnection: (GamepadConnection -> unit) ->
      unit

  val pollGestures: trigger: (GestureDelta -> unit) -> unit

module Input =
  val internal create: gestures: Gesture list -> IInput
