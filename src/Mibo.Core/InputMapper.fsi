namespace Mibo.Input

open System
open Mibo.Elmish

/// <summary>
/// Represents a physical hardware input trigger, expressed in backend-neutral
/// codes so an <see cref="T:Mibo.Input.InputMap`1"/> is portable across backends.
/// </summary>
[<Struct>]
type Trigger =
  | Key of keyCode: KeyCode
  | KeyCombo of keyCombo: Set<KeyCode>
  | MouseButton of mouseButton: MouseButtonCode
  | GamepadButton of player: int * gamepadButton: GamepadButtonCode

/// <summary>
/// Configuration mapping game actions to their trigger inputs.
/// </summary>
/// <remarks>
/// An InputMap is backend-neutral: it stores <see cref="T:Mibo.Input.Trigger"/>
/// values rather than native key/button types, so the same map works on every
/// backend. Build maps with the <see cref="M:Mibo.Input.InputMap"/> module helpers.
/// </remarks>
type InputMap<'Action when 'Action: comparison> = {
  ActionToTriggers: Map<'Action, Trigger list>
  TriggerToActions: Map<Trigger, 'Action list>
}

/// Functions for building InputMap configurations.
module InputMap =
  val empty: InputMap<'a> when 'a: comparison

  val bind:
    action: 'Action ->
    trigger: Trigger ->
    map: InputMap<'Action> ->
      InputMap<'Action>
      when 'Action: comparison

  val key:
    action: 'Action -> k: KeyCode -> map: InputMap<'Action> -> InputMap<'Action>
      when 'Action: comparison

  val keyCombo:
    action: 'Action ->
    keys: Set<KeyCode> ->
    map: InputMap<'Action> ->
      InputMap<'Action>
      when 'Action: comparison

  val mouse:
    action: 'Action ->
    btn: MouseButtonCode ->
    map: InputMap<'Action> ->
      InputMap<'Action>
      when 'Action: comparison

  val gamepadButton:
    action: 'Action ->
    player: int ->
    btn: GamepadButtonCode ->
    map: InputMap<'Action> ->
      InputMap<'Action>
      when 'Action: comparison

/// <summary>
/// Runtime state tracking which actions are currently active.
/// </summary>
/// <remarks>
/// ActionState is the "output" of the input mapping system. It tells you
/// which actions are held, just started, or just released.
/// </remarks>
/// <example>
/// <code>
/// if actionState.Started.Contains Jump then
///     // Player just pressed jump this frame
///
/// if actionState.Held.Contains MoveLeft then
///     // Player is holding left
/// </code>
/// </example>
type ActionState<'Action when 'Action: comparison> = {
  Held: Set<'Action>
  Started: Set<'Action>
  Released: Set<'Action>
  Values: Map<'Action, float32>
  HeldTriggers: Set<Trigger>
}

module ActionState =
  val empty: ActionState<'a> when 'a: comparison

  /// <summary>
  /// Pure state-update for a single trigger transition. Backend-agnostic: the
  /// caller supplies <c>isDown</c>, so this function never touches a native API.
  /// </summary>
  val update:
    map: InputMap<'Action> ->
    isDown: bool ->
    trigger: Trigger ->
    state: ActionState<'Action> ->
      ActionState<'Action>
      when 'Action: comparison

  val nextFrame:
    state: ActionState<'Action> -> ActionState<'Action> when 'Action: comparison

  /// <summary>
  /// Merges a freshly built state into the current one: the edge events
  /// (<c>Started</c>/<c>Released</c>) UNION — several deltas arriving between two
  /// consumptions must not drop the earlier deltas' edges (a mouse-move build has
  /// empty edges and would otherwise wipe a key delta's events) — while
  /// <c>Held</c>/<c>Values</c>/<c>HeldTriggers</c> stay last-wins: they are the current
  /// truth, not events. Pairs with <see cref="M:Mibo.Input.ActionState.nextFrame"/>:
  /// the adaptive input subscription clears the edges at the post drain after
  /// <c>Update</c>, so the next merge starts from an empty edge set.
  /// </summary>
  /// <param name="current">The root's current state — its edges may already hold unread events.</param>
  /// <param name="incoming">The freshly built state — its edges are the new delta's events.</param>
  val mergeEdges:
    current: ActionState<'Action> ->
    incoming: ActionState<'Action> ->
      ActionState<'Action>
      when 'Action: comparison

/// <summary>
/// Service interface for input mapping. The contract lives in Core; each backend
/// supplies an implementation that polls its native API to evaluate whether each
/// <see cref="T:Mibo.Input.Trigger"/> is held.
/// </summary>
type IInputMapper<'Action when 'Action: comparison> =
  abstract CurrentState: ActionState<'Action>
  abstract Update: unit -> unit

/// <summary>Service accessors for the registered <see cref="T:Mibo.Input.IInputMapper`1"/>.</summary>
module InputMapper =
  /// <summary>Attempts to get the registered <see cref="T:Mibo.Input.IInputMapper`1"/> service.</summary>
  val tryGetService:
    ctx: GameContext -> IInputMapper<'Action> voption when 'Action: comparison

  /// <summary>Gets the registered <see cref="T:Mibo.Input.IInputMapper`1"/> service.</summary>
  /// <exception cref="T:System.Exception">Thrown when no IInputMapper is registered (use Program.withInputMapper).</exception>
  val getService:
    ctx: GameContext -> IInputMapper<'Action> when 'Action: comparison

  /// <summary>Creates the runtime-neutral polling mapper.</summary>
  val internal createService:
    input: IInput -> initialMap: InputMap<'Action> -> IInputMapper<'Action>
      when 'Action: comparison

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

  val internal attachDeltas:
    getMap: (unit -> InputMap<'Action>) ->
    ctx: GameContext ->
    emit: (ActionState<'Action> -> unit) ->
      IDisposable
      when 'Action: comparison
