namespace Mibo.Input

open System
open Microsoft.Xna.Framework.Input
open Mibo.Elmish

[<AutoOpen>]
module internal InputMapperDeltas =
  val internal buildActions:
    getMap: (unit -> InputMap<'Action>) ->
    prevComboStates: Map<Set<KeyCode>, bool> ->
    prevHeldActions: Set<'Action> ->
    pressed: Trigger array ->
    released: Trigger array ->
    isKeyDown: (KeyCode -> bool) ->
    isMouseButtonDown: (MouseButtonCode -> bool) ->
    isGamepadButtonDown: (int -> GamepadButtonCode -> bool) ->
      ActionState<'Action> * Map<Set<KeyCode>, bool>
      when 'Action: comparison

  val internal isKeyDownFor: kb: KeyboardState -> k: KeyCode -> bool

  val internal isMouseButtonDownFor:
    ms: MouseState -> b: MouseButtonCode -> bool

  val internal isGamepadButtonDownFor:
    gp: GamePadState -> playerIndex: int -> b: GamepadButtonCode -> bool

  /// Attaches the three delta subscriptions; every keyboard/mouse/gamepad
  /// delta builds a fresh <see cref="T:Mibo.Input.ActionState`1"/> (event time,
  /// owner thread — during the host's input poll) and hands it to
  /// <paramref name="emit"/>. Shared by <see cref="M:Mibo.Input.InputMapper.subscribe"/>
  /// (emits a message) and <see cref="M:Mibo.Input.InputMapper.subscribeAdaptive"/>
  /// (emits a deferred root write) — the emit step is the only difference.
  val internal attachDeltas:
    getMap: (unit -> InputMap<'Action>) ->
    ctx: GameContext ->
    emit: (ActionState<'Action> -> unit) ->
      IDisposable
      when 'Action: comparison
