namespace Mibo.Input

open System
open System.Numerics

// ─────────────────────────────────────────────────────────────────────────────
// Backend-neutral logical input codes.
//
// These are struct DUs (not enums) on purpose:
//  - exhaustive pattern matching in user code (the compiler proves completeness)
//  - no invalid values at runtime (unlike enums, which can hold any int)
//  - closed type: a third backend (SDL, Silk, ...) can be added without changing
//    these types — it just translates its native codes to/from these cases.
//
// Each DU has an `Unknown` case: a backend maps any native input it does not
// recognize to `Unknown` rather than fabricating a value. Note that the default
// raylib polling implementation filters out `Unknown` values at the polling
// boundary to avoid flooding the input queue with indistinguishable events.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Backend-neutral keyboard key. Covers the standard US-layout key set that any
/// game backend (raylib, MonoGame, SDL, …) can produce.
/// </summary>
/// <remarks>
/// Backends translate their native key types to this DU at the input boundary.
/// Any native key with no logical equivalent maps to <see cref="F:Mibo.Input.KeyCode.Unknown"/>.
/// Cases are <c>RequireQualifiedAccess</c> because names like <c>Up</c>/<c>Down</c>/<c>Left</c>/<c>Right</c>
/// would otherwise collide with user DU cases when <c>Mibo.Input</c> is opened.
/// Always write <c>KeyCode.W</c>, <c>KeyCode.Space</c>, etc.
/// </remarks>
[<Struct>]
[<RequireQualifiedAccess>]
type KeyCode =
  // Letters
  | A
  | B
  | C
  | D
  | E
  | F
  | G
  | H
  | I
  | J
  | K
  | L
  | M
  | N
  | O
  | P
  | Q
  | R
  | S
  | T
  | U
  | V
  | W
  | X
  | Y
  | Z
  // Digits (top row)
  | D0
  | D1
  | D2
  | D3
  | D4
  | D5
  | D6
  | D7
  | D8
  | D9
  // Function keys
  | F1
  | F2
  | F3
  | F4
  | F5
  | F6
  | F7
  | F8
  | F9
  | F10
  | F11
  | F12
  // Arrow / navigation cluster
  | Up
  | Down
  | Left
  | Right
  | PageUp
  | PageDown
  | Home
  | End
  | Insert
  | Delete
  // Editing / control
  | Space
  | Enter
  | Escape
  | Tab
  | Backspace
  | CapsLock
  // Modifiers
  | LeftShift
  | RightShift
  | LeftControl
  | RightControl
  | LeftAlt
  | RightAlt
  | LeftSuper
  | RightSuper
  // Punctuation / symbol keys (US layout)
  | Grave
  | Minus
  | Equal
  | LeftBracket
  | RightBracket
  | Backslash
  | Semicolon
  | Apostrophe
  | Comma
  | Period
  | Slash
  // Keypad
  | Kp0
  | Kp1
  | Kp2
  | Kp3
  | Kp4
  | Kp5
  | Kp6
  | Kp7
  | Kp8
  | Kp9
  | KpDecimal
  | KpDivide
  | KpMultiply
  | KpSubtract
  | KpAdd
  | KpEnter
  | KpEqual
  // Media / system
  | PrintScreen
  | ScrollLock
  | Pause
  | Menu
  // Locks / indicators
  | NumLock
  // Fallback
  | Unknown

/// <summary>
/// Backend-neutral mouse button.
/// </summary>
[<Struct>]
[<RequireQualifiedAccess>]
type MouseButtonCode =
  | Left
  | Right
  | Middle
  | Extra1
  | Extra2
  | Extra3
  | Extra4
  | Unknown

/// <summary>
/// Backend-neutral gamepad button, following the standard gamepad layout
/// (face buttons, D-pad, shoulder/bumper, stick clicks). Backends map their
/// native ordering (which differs between raylib and MonoGame) onto this DU.
/// </summary>
[<Struct>]
[<RequireQualifiedAccess>]
type GamepadButtonCode =
  // Face buttons (backend maps to its own up/right/down/left convention)
  | FaceUp
  | FaceRight
  | FaceDown
  | FaceLeft
  // Shoulder / bumper
  | LeftShoulder
  | RightShoulder
  // Triggers are exposed as analog values (see GamepadAnalog); some backends
  // also report a digital trigger press, so we include them here.
  | LeftTrigger
  | RightTrigger
  // Stick clicks
  | LeftStick
  | RightStick
  // Select / Start / Home
  | Select
  | Start
  | Home
  // D-pad
  | DPadUp
  | DPadRight
  | DPadDown
  | DPadLeft
  | Unknown

/// <summary>
/// Backend-neutral touch gesture kind.
/// </summary>
/// <remarks>
/// Note: there is deliberately no <c>None</c> case — "no gesture detected" is
/// expressed with <c>voption</c> (e.g. <c>GestureDelta voption</c>) to avoid
/// colliding with F#'s <c>Option.None</c> when <c>Mibo.Input</c> is opened.
/// </remarks>
[<Struct>]
[<RequireQualifiedAccess>]
type GestureKind =
  | Tap
  | DoubleTap
  | Hold
  | Drag
  | SwipeRight
  | SwipeLeft
  | SwipeUp
  | SwipeDown
  | Pinch
  | Unknown

// ─────────────────────────────────────────────────────────────────────────────
// Delta types (backend-neutral: use the codes above + System.Numerics vectors).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Keyboard state delta containing keys that changed this frame.</summary>
[<Struct>]
type KeyboardDelta = {
  Pressed: KeyCode[]
  Released: KeyCode[]
}

/// <summary>Mouse button state changes for a single frame.</summary>
[<Struct>]
type MouseButtons = {
  Pressed: MouseButtonCode[]
  Released: MouseButtonCode[]
}

/// <summary>Mouse state delta containing position and button changes.</summary>
[<Struct>]
type MouseDelta = {
  Position: Vector2
  PositionDelta: Vector2
  Buttons: MouseButtons
  ScrollDelta: float32
  ScrollDeltaV: Vector2
}

/// <summary>Touch point state for tracking individual touch lifecycle.</summary>
[<Struct>]
[<RequireQualifiedAccess>]
type TouchState =
  | Pressed
  | Moved
  | Released

/// <summary>A single touch point for touch input.</summary>
[<Struct>]
type TouchPoint = {
  Id: int
  Position: Vector2
  State: TouchState
}

/// <summary>Touch input state containing all active touch points.</summary>
[<Struct>]
type TouchDelta = { Touches: TouchPoint[] }

/// <summary>Gamepad button state changes for a single frame.</summary>
[<Struct>]
type GamepadButtons = {
  Pressed: GamepadButtonCode[]
  Released: GamepadButtonCode[]
}

/// <summary>Gamepad analog input values (thumbsticks and triggers).</summary>
/// <remarks>Thumbsticks range from -1 to 1, triggers range from 0 to 1.</remarks>
[<Struct>]
type GamepadAnalog = {
  LeftThumbstick: Vector2
  RightThumbstick: Vector2
  LeftTrigger: float32
  RightTrigger: float32
}

/// <summary>Per-player gamepad delta containing button and analog changes.</summary>
[<Struct>]
type GamepadDelta = {
  PlayerIndex: int
  Buttons: GamepadButtons
  Analog: GamepadAnalog
}

/// <summary>Gamepad connection state change event.</summary>
[<Struct>]
type GamepadConnection = { PlayerIndex: int; IsConnected: bool }

/// <summary>Gesture detection events for touch-capable devices.</summary>
[<Struct>]
type GestureDelta = {
  Gesture: GestureKind
  HoldDuration: float32
  DragVector: Vector2
  DragAngle: float32
  PinchVector: Vector2
  PinchAngle: float32
}

// ─────────────────────────────────────────────────────────────────────────────
// IInput contract (lives in Core; backend supplies the implementation).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Mouse capture mode for first-person / pointer-lock style input.
/// </summary>
[<RequireQualifiedAccess>]
type MouseCapture =
  /// <summary>Normal cursor behavior — the OS cursor moves freely within the window.</summary>
  | Free
  /// <summary>
  /// The cursor is hidden and confined; mouse movement produces deltas that
  /// allow unlimited rotation (e.g. first-person camera look). The backend
  /// implements this via its native mechanism (raylib's DisableCursor,
  /// MonoGame's re-center-after-poll).
  /// </summary>
  | Captured

/// <summary>
/// Per-game input service providing reactive observables for hardware input.
/// </summary>
/// <remarks>
/// The contract is defined in <c>Mibo.Core</c>; each backend
/// (<c>Mibo.Raylib</c>, <c>Mibo.MonoGame</c>) supplies a concrete implementation
/// that polls its native API and emits backend-neutral delta values.
/// Implementations are registered into <see cref="T:Mibo.Elmish.GameContext"/>
/// by the runtime host and accessed via <see cref="M:Mibo.Input.Input.getService"/>.
/// </remarks>
type IInput =
  abstract Poll: unit -> unit
  abstract SetMouseCapture: MouseCapture -> unit
  /// <summary>Returns whether the key is currently held.</summary>
  abstract IsKeyDown: key: KeyCode -> bool
  /// <summary>Returns whether the mouse button is currently held.</summary>
  abstract IsMouseButtonDown: button: MouseButtonCode -> bool
  /// <summary>Returns whether a gamepad button is currently held.</summary>
  abstract IsGamepadButtonDown: player: int * button: GamepadButtonCode -> bool
  abstract KeyboardDelta: IObservable<KeyboardDelta>
  abstract MouseDelta: IObservable<MouseDelta>
  abstract TouchDelta: IObservable<TouchDelta>
  abstract GamepadDelta: IObservable<GamepadDelta>
  abstract GamepadConnection: IObservable<GamepadConnection>
  abstract GestureDelta: IObservable<GestureDelta>

/// <summary>Parses a backend-neutral key name.</summary>
module KeyCode =
  /// <summary>
  /// Parses a key name, ignoring case. Accepts the KeyCode case names, the
  /// short aliases Esc and 0..9, and returns ValueNone for Unknown or an
  /// unrecognized name.
  /// </summary>
  let tryParse(text: string) : KeyCode voption =
    if String.IsNullOrWhiteSpace text then
      ValueNone
    else
      match text.Trim().ToLowerInvariant() with
      | "a" -> ValueSome KeyCode.A
      | "b" -> ValueSome KeyCode.B
      | "c" -> ValueSome KeyCode.C
      | "d" -> ValueSome KeyCode.D
      | "e" -> ValueSome KeyCode.E
      | "f" -> ValueSome KeyCode.F
      | "g" -> ValueSome KeyCode.G
      | "h" -> ValueSome KeyCode.H
      | "i" -> ValueSome KeyCode.I
      | "j" -> ValueSome KeyCode.J
      | "k" -> ValueSome KeyCode.K
      | "l" -> ValueSome KeyCode.L
      | "m" -> ValueSome KeyCode.M
      | "n" -> ValueSome KeyCode.N
      | "o" -> ValueSome KeyCode.O
      | "p" -> ValueSome KeyCode.P
      | "q" -> ValueSome KeyCode.Q
      | "r" -> ValueSome KeyCode.R
      | "s" -> ValueSome KeyCode.S
      | "t" -> ValueSome KeyCode.T
      | "u" -> ValueSome KeyCode.U
      | "v" -> ValueSome KeyCode.V
      | "w" -> ValueSome KeyCode.W
      | "x" -> ValueSome KeyCode.X
      | "y" -> ValueSome KeyCode.Y
      | "z" -> ValueSome KeyCode.Z
      | "d0" -> ValueSome KeyCode.D0
      | "d1" -> ValueSome KeyCode.D1
      | "d2" -> ValueSome KeyCode.D2
      | "d3" -> ValueSome KeyCode.D3
      | "d4" -> ValueSome KeyCode.D4
      | "d5" -> ValueSome KeyCode.D5
      | "d6" -> ValueSome KeyCode.D6
      | "d7" -> ValueSome KeyCode.D7
      | "d8" -> ValueSome KeyCode.D8
      | "d9" -> ValueSome KeyCode.D9
      | "f1" -> ValueSome KeyCode.F1
      | "f2" -> ValueSome KeyCode.F2
      | "f3" -> ValueSome KeyCode.F3
      | "f4" -> ValueSome KeyCode.F4
      | "f5" -> ValueSome KeyCode.F5
      | "f6" -> ValueSome KeyCode.F6
      | "f7" -> ValueSome KeyCode.F7
      | "f8" -> ValueSome KeyCode.F8
      | "f9" -> ValueSome KeyCode.F9
      | "f10" -> ValueSome KeyCode.F10
      | "f11" -> ValueSome KeyCode.F11
      | "f12" -> ValueSome KeyCode.F12
      | "up" -> ValueSome KeyCode.Up
      | "down" -> ValueSome KeyCode.Down
      | "left" -> ValueSome KeyCode.Left
      | "right" -> ValueSome KeyCode.Right
      | "pageup" -> ValueSome KeyCode.PageUp
      | "pagedown" -> ValueSome KeyCode.PageDown
      | "home" -> ValueSome KeyCode.Home
      | "end" -> ValueSome KeyCode.End
      | "insert" -> ValueSome KeyCode.Insert
      | "delete" -> ValueSome KeyCode.Delete
      | "space" -> ValueSome KeyCode.Space
      | "enter" -> ValueSome KeyCode.Enter
      | "escape" -> ValueSome KeyCode.Escape
      | "tab" -> ValueSome KeyCode.Tab
      | "backspace" -> ValueSome KeyCode.Backspace
      | "capslock" -> ValueSome KeyCode.CapsLock
      | "leftshift" -> ValueSome KeyCode.LeftShift
      | "rightshift" -> ValueSome KeyCode.RightShift
      | "leftcontrol" -> ValueSome KeyCode.LeftControl
      | "rightcontrol" -> ValueSome KeyCode.RightControl
      | "leftalt" -> ValueSome KeyCode.LeftAlt
      | "rightalt" -> ValueSome KeyCode.RightAlt
      | "leftsuper" -> ValueSome KeyCode.LeftSuper
      | "rightsuper" -> ValueSome KeyCode.RightSuper
      | "grave" -> ValueSome KeyCode.Grave
      | "minus" -> ValueSome KeyCode.Minus
      | "equal" -> ValueSome KeyCode.Equal
      | "leftbracket" -> ValueSome KeyCode.LeftBracket
      | "rightbracket" -> ValueSome KeyCode.RightBracket
      | "backslash" -> ValueSome KeyCode.Backslash
      | "semicolon" -> ValueSome KeyCode.Semicolon
      | "apostrophe" -> ValueSome KeyCode.Apostrophe
      | "comma" -> ValueSome KeyCode.Comma
      | "period" -> ValueSome KeyCode.Period
      | "slash" -> ValueSome KeyCode.Slash
      | "kp0" -> ValueSome KeyCode.Kp0
      | "kp1" -> ValueSome KeyCode.Kp1
      | "kp2" -> ValueSome KeyCode.Kp2
      | "kp3" -> ValueSome KeyCode.Kp3
      | "kp4" -> ValueSome KeyCode.Kp4
      | "kp5" -> ValueSome KeyCode.Kp5
      | "kp6" -> ValueSome KeyCode.Kp6
      | "kp7" -> ValueSome KeyCode.Kp7
      | "kp8" -> ValueSome KeyCode.Kp8
      | "kp9" -> ValueSome KeyCode.Kp9
      | "kpdecimal" -> ValueSome KeyCode.KpDecimal
      | "kpdivide" -> ValueSome KeyCode.KpDivide
      | "kpmultiply" -> ValueSome KeyCode.KpMultiply
      | "kpsubtract" -> ValueSome KeyCode.KpSubtract
      | "kpadd" -> ValueSome KeyCode.KpAdd
      | "kpenter" -> ValueSome KeyCode.KpEnter
      | "kpequal" -> ValueSome KeyCode.KpEqual
      | "printscreen" -> ValueSome KeyCode.PrintScreen
      | "scrolllock" -> ValueSome KeyCode.ScrollLock
      | "pause" -> ValueSome KeyCode.Pause
      | "menu" -> ValueSome KeyCode.Menu
      | "numlock" -> ValueSome KeyCode.NumLock
      | "esc" -> ValueSome KeyCode.Escape
      | "0" -> ValueSome KeyCode.D0
      | "1" -> ValueSome KeyCode.D1
      | "2" -> ValueSome KeyCode.D2
      | "3" -> ValueSome KeyCode.D3
      | "4" -> ValueSome KeyCode.D4
      | "5" -> ValueSome KeyCode.D5
      | "6" -> ValueSome KeyCode.D6
      | "7" -> ValueSome KeyCode.D7
      | "8" -> ValueSome KeyCode.D8
      | "9" -> ValueSome KeyCode.D9
      | _ -> ValueNone

/// <summary>Parses a backend-neutral mouse button name.</summary>
module MouseButtonCode =
  /// <summary>
  /// Parses a mouse button name, ignoring case. Returns ValueNone for Unknown
  /// or an unrecognized name.
  /// </summary>
  let tryParse(text: string) : MouseButtonCode voption =
    if String.IsNullOrWhiteSpace text then
      ValueNone
    else
      match text.Trim().ToLowerInvariant() with
      | "left" -> ValueSome MouseButtonCode.Left
      | "right" -> ValueSome MouseButtonCode.Right
      | "middle" -> ValueSome MouseButtonCode.Middle
      | "extra1" -> ValueSome MouseButtonCode.Extra1
      | "extra2" -> ValueSome MouseButtonCode.Extra2
      | "extra3" -> ValueSome MouseButtonCode.Extra3
      | "extra4" -> ValueSome MouseButtonCode.Extra4
      | _ -> ValueNone

/// <summary>Parses a backend-neutral gamepad button name.</summary>
module GamepadButtonCode =
  /// <summary>
  /// Parses a gamepad button name, ignoring case. Accepts the GamepadButtonCode
  /// case names and the Xbox face aliases A, B, X and Y. Returns ValueNone for
  /// Unknown or an unrecognized name.
  /// </summary>
  let tryParse(text: string) : GamepadButtonCode voption =
    if String.IsNullOrWhiteSpace text then
      ValueNone
    else
      match text.Trim().ToLowerInvariant() with
      | "faceup" -> ValueSome GamepadButtonCode.FaceUp
      | "faceright" -> ValueSome GamepadButtonCode.FaceRight
      | "facedown" -> ValueSome GamepadButtonCode.FaceDown
      | "faceleft" -> ValueSome GamepadButtonCode.FaceLeft
      | "leftshoulder" -> ValueSome GamepadButtonCode.LeftShoulder
      | "rightshoulder" -> ValueSome GamepadButtonCode.RightShoulder
      | "lefttrigger" -> ValueSome GamepadButtonCode.LeftTrigger
      | "righttrigger" -> ValueSome GamepadButtonCode.RightTrigger
      | "leftstick" -> ValueSome GamepadButtonCode.LeftStick
      | "rightstick" -> ValueSome GamepadButtonCode.RightStick
      | "select" -> ValueSome GamepadButtonCode.Select
      | "start" -> ValueSome GamepadButtonCode.Start
      | "home" -> ValueSome GamepadButtonCode.Home
      | "dpadup" -> ValueSome GamepadButtonCode.DPadUp
      | "dpadright" -> ValueSome GamepadButtonCode.DPadRight
      | "dpaddown" -> ValueSome GamepadButtonCode.DPadDown
      | "dpadleft" -> ValueSome GamepadButtonCode.DPadLeft
      | "y" -> ValueSome GamepadButtonCode.FaceUp
      | "b" -> ValueSome GamepadButtonCode.FaceRight
      | "a" -> ValueSome GamepadButtonCode.FaceDown
      | "x" -> ValueSome GamepadButtonCode.FaceLeft
      | _ -> ValueNone
