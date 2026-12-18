namespace Mibo.Input

open System
open System.Numerics
open Mibo.Elmish

/// <summary>Keyboard subscription helpers.</summary>
module Keyboard =
  val listen:
    onPressed: (KeyCode -> 'Msg) ->
    onReleased: (KeyCode -> 'Msg) ->
    ctx: GameContext ->
      Sub<'Msg>

  val onPressed: handler: (KeyCode -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
  val onReleased: handler: (KeyCode -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

/// <summary>Mouse subscription helpers.</summary>
module Mouse =
  val listen: handler: (MouseDelta -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
  val onMove: handler: (Vector2 -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

  val onButton:
    handler: (MouseButtonCode * Vector2 -> 'Msg) ->
    ctx: GameContext ->
      Sub<'Msg>

  val onLeftClick: handler: (Vector2 -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
  val onRightClick: handler: (Vector2 -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
  val onScroll: handler: (float32 -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

/// <summary>Touch subscription helpers.</summary>
module Touch =
  val listen:
    handler: (TouchPoint array -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

/// <summary>Gamepad subscription helpers.</summary>
module Gamepad =
  val listen: handler: (GamepadDelta -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

  val listenPlayer:
    player: int ->
    handler: (GamepadDelta -> 'Msg) ->
    ctx: GameContext ->
      Sub<'Msg>

  val onConnected: handler: (int -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
  val onDisconnected: handler: (int -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

  val onConnectionChange:
    handler: (GamepadConnection -> 'Msg) -> ctx: GameContext -> Sub<'Msg>

/// <summary>Gesture subscription helpers.</summary>
module Gesture =
  val listen: handler: (GestureDelta -> 'Msg) -> ctx: GameContext -> Sub<'Msg>
