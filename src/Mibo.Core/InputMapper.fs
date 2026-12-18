namespace Mibo.Input

open System
open Mibo.Elmish

// ─────────────────────────────────────────────────────────────────────────────
// Trigger: a physical hardware input that an action can be bound to.
//
// Uses the Core-neutral KeyCode / MouseButtonCode / GamepadButtonCode, so an
// InputMap can be authored and persisted without any backend reference. The
// backend's IInputMapper implementation translates "is this trigger held?" via
// its native API.
// ─────────────────────────────────────────────────────────────────────────────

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
  let empty = {
    ActionToTriggers = Map.empty
    TriggerToActions = Map.empty
  }

  let bind (action: 'Action) (trigger: Trigger) (map: InputMap<'Action>) =
    let existingTriggers =
      map.ActionToTriggers |> Map.tryFind action |> Option.defaultValue []

    let existingActions =
      map.TriggerToActions |> Map.tryFind trigger |> Option.defaultValue []

    {
      ActionToTriggers =
        map.ActionToTriggers |> Map.add action (trigger :: existingTriggers)
      TriggerToActions =
        map.TriggerToActions |> Map.add trigger (action :: existingActions)
    }

  let key (action: 'Action) (k: KeyCode) (map: InputMap<'Action>) =
    bind action (Key k) map

  let keyCombo (action: 'Action) (keys: Set<KeyCode>) (map: InputMap<'Action>) =
    bind action (KeyCombo keys) map

  let mouse (action: 'Action) (btn: MouseButtonCode) (map: InputMap<'Action>) =
    bind action (MouseButton btn) map

  let gamepadButton
    (action: 'Action)
    (player: int)
    (btn: GamepadButtonCode)
    (map: InputMap<'Action>)
    =
    bind action (GamepadButton(player, btn)) map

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
  let empty = {
    Held = Set.empty
    Started = Set.empty
    Released = Set.empty
    Values = Map.empty
    HeldTriggers = Set.empty
  }

  /// <summary>
  /// Pure state-update for a single trigger transition. Backend-agnostic: the
  /// caller supplies <c>isDown</c>, so this function never touches a native API.
  /// </summary>
  let update
    (map: InputMap<'Action>)
    (isDown: bool)
    (trigger: Trigger)
    (state: ActionState<'Action>)
    : ActionState<'Action> =
    let newHeldTriggers =
      if isDown then
        state.HeldTriggers |> Set.add trigger
      else
        state.HeldTriggers |> Set.remove trigger

    let actions =
      map.TriggerToActions |> Map.tryFind trigger |> Option.defaultValue []

    let mutable newHeld = state.Held
    let mutable newStarted = state.Started
    let mutable newReleased = state.Released
    let mutable newValues = state.Values

    for action in actions do
      let allTriggers =
        map.ActionToTriggers |> Map.tryFind action |> Option.defaultValue []

      let isActionHeld = allTriggers |> List.exists newHeldTriggers.Contains

      let wasHeld = state.Held.Contains action

      if isActionHeld && not wasHeld then
        newHeld <- newHeld |> Set.add action
        newStarted <- newStarted |> Set.add action
        newValues <- newValues |> Map.add action 1.0f
      elif not isActionHeld && wasHeld then
        newHeld <- newHeld |> Set.remove action
        newReleased <- newReleased |> Set.add action
        newValues <- newValues |> Map.remove action

    {
      Held = newHeld
      Started = newStarted
      Released = newReleased
      Values = newValues
      HeldTriggers = newHeldTriggers
    }

  let nextFrame(state: ActionState<'Action>) = {
    state with
        Started = Set.empty
        Released = Set.empty
  }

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
  let mergeEdges
    (current: ActionState<'Action>)
    (incoming: ActionState<'Action>)
    : ActionState<'Action> = {
    incoming with
        Started = Set.union current.Started incoming.Started
        Released = Set.union current.Released incoming.Released
  }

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
  let tryGetService<'Action when 'Action: comparison>
    (ctx: GameContext)
    : IInputMapper<'Action> voption =
    GameContext.tryGetService<IInputMapper<'Action>> ctx

  /// <summary>Gets the registered <see cref="T:Mibo.Input.IInputMapper`1"/> service.</summary>
  /// <exception cref="T:System.Exception">Thrown when no IInputMapper is registered (use Program.withInputMapper).</exception>
  let getService<'Action when 'Action: comparison>
    (ctx: GameContext)
    : IInputMapper<'Action> =
    match tryGetService<'Action> ctx with
    | ValueSome m -> m
    | ValueNone ->
      failwith
        "IInputMapper service not registered. Add RaylibProgram.withInputMapper or MonoGameProgram.withInputMapper to your program."

  /// <summary>
  /// Creates the runtime-neutral polling mapper. Every <c>Update</c> reads the
  /// current held state from <paramref name="input"/> and derives Started and
  /// Released from the transition against the previous held set.
  /// </summary>
  let internal createService
    (input: IInput)
    (initialMap: InputMap<'Action>)
    : IInputMapper<'Action> =
    let mutable map = initialMap
    let mutable state = ActionState.empty
    let mutable prevComboStates = Map.empty<Set<KeyCode>, bool>

    {
      new IInputMapper<'Action> with
        member _.CurrentState = state

        member _.Update() =
          let mutable started = Set.empty
          let mutable releasedSet = Set.empty
          let mutable held = Set.empty
          let mutable heldTriggers = Set.empty
          let mutable values = Map.empty
          let prevHeld = state.Held

          for kv in map.TriggerToActions do
            let isDown =
              match kv.Key with
              | Key k -> input.IsKeyDown k
              | KeyCombo keys -> keys |> Set.forall(fun k -> input.IsKeyDown k)
              | MouseButton b -> input.IsMouseButtonDown b
              | GamepadButton(p, b) -> input.IsGamepadButtonDown(p, b)

            if isDown then
              heldTriggers <- heldTriggers |> Set.add kv.Key

              for a in kv.Value do
                held <- held |> Set.add a
                values <- values |> Map.add a 1.0f

            match kv.Key with
            | KeyCombo keys ->
              let wasHeld =
                prevComboStates |> Map.tryFind keys |> Option.defaultValue false

              prevComboStates <- prevComboStates |> Map.add keys isDown

              if isDown && not wasHeld then
                for a in kv.Value do
                  if not(prevHeld.Contains a) then
                    started <- started |> Set.add a
              elif not isDown && wasHeld then
                for a in kv.Value do
                  releasedSet <- releasedSet |> Set.add a
            | _ -> ()

          for a in held do
            if not(prevHeld.Contains a) then
              started <- started |> Set.add a

          for a in prevHeld do
            if not(held.Contains a) then
              releasedSet <- releasedSet |> Set.add a

          releasedSet <-
            releasedSet |> Set.filter(fun a -> not(held.Contains a))

          state <- {
            Held = held
            Started = started
            Released = releasedSet
            Values = values
            HeldTriggers = heldTriggers
          }
    }

[<AutoOpen>]
module internal InputMapperDeltas =

  let internal buildActions
    (getMap: unit -> InputMap<'Action>)
    (prevComboStates: Map<Set<KeyCode>, bool>)
    (prevHeldActions: Set<'Action>)
    (pressed: Trigger[])
    (released: Trigger[])
    (isKeyDown: KeyCode -> bool)
    (isMouseButtonDown: MouseButtonCode -> bool)
    (isGamepadButtonDown: int -> GamepadButtonCode -> bool)
    : ActionState<'Action> * Map<Set<KeyCode>, bool> =
    let map = getMap()
    let mutable started = Set.empty
    let mutable releasedSet = Set.empty
    let mutable held = Set.empty
    let mutable heldTriggers = Set.empty
    let mutable values = Map.empty
    let mutable comboStates = prevComboStates

    let startIfNew(a: 'Action) =
      if not(prevHeldActions.Contains a) then
        started <- started |> Set.add a

    for kv in map.TriggerToActions do
      let isDown =
        match kv.Key with
        | Key k -> isKeyDown k
        | KeyCombo keys -> keys |> Set.forall isKeyDown
        | MouseButton b -> isMouseButtonDown b
        | GamepadButton(p, b) -> isGamepadButtonDown p b

      if isDown then
        heldTriggers <- heldTriggers |> Set.add kv.Key

        for a in kv.Value do
          held <- held |> Set.add a
          values <- values |> Map.add a 1.0f

      match kv.Key with
      | KeyCombo keys ->
        let wasHeld =
          comboStates |> Map.tryFind keys |> Option.defaultValue false

        comboStates <- comboStates |> Map.add keys isDown

        if isDown && not wasHeld then
          for a in kv.Value do
            startIfNew a
        elif not isDown && wasHeld then
          for a in kv.Value do
            releasedSet <- releasedSet |> Set.add a
      | _ -> ()

    for t in pressed do
      map.TriggerToActions
      |> Map.tryFind t
      |> Option.iter(fun actions ->
        for a in actions do
          startIfNew a)

    for t in released do
      map.TriggerToActions
      |> Map.tryFind t
      |> Option.iter(fun actions ->
        for a in actions do
          releasedSet <- releasedSet |> Set.add a)

    releasedSet <- releasedSet |> Set.filter(fun a -> not(held.Contains a))

    ({
      Held = held
      Started = started
      Released = releasedSet
      Values = values
      HeldTriggers = heldTriggers
     },
     comboStates)

  /// Attaches the three delta subscriptions. Each delta rebuilds the action
  /// state from the current held queries, so hardware and synthetic input use
  /// the same path.
  let internal attachDeltas
    (getMap: unit -> InputMap<'Action>)
    (ctx: GameContext)
    (emit: ActionState<'Action> -> unit)
    : IDisposable =
    let input = Input.getService ctx
    let mutable prevComboStates = Map.empty<Set<KeyCode>, bool>
    let mutable prevHeldActions = Set.empty<'Action>

    let doBuild (pressed: Trigger[]) (released: Trigger[]) =
      let state, newComboStates =
        buildActions
          getMap
          prevComboStates
          prevHeldActions
          pressed
          released
          (fun k -> input.IsKeyDown k)
          (fun b -> input.IsMouseButtonDown b)
          (fun p b -> input.IsGamepadButtonDown(p, b))

      prevComboStates <- newComboStates
      prevHeldActions <- state.Held
      state

    let subKey: IDisposable =
      input.KeyboardDelta.Subscribe(fun (d: KeyboardDelta) ->
        let pressed = d.Pressed |> Array.map Key
        let released = d.Released |> Array.map Key
        emit(doBuild pressed released))

    let subMouse: IDisposable =
      input.MouseDelta.Subscribe(fun (d: MouseDelta) ->
        let pressed = d.Buttons.Pressed |> Array.map Trigger.MouseButton
        let released = d.Buttons.Released |> Array.map Trigger.MouseButton
        emit(doBuild pressed released))

    let subGamepad: IDisposable =
      input.GamepadDelta.Subscribe(fun (d: GamepadDelta) ->
        let pressed =
          d.Buttons.Pressed
          |> Array.map(fun b -> Trigger.GamepadButton(d.PlayerIndex, b))

        let released =
          d.Buttons.Released
          |> Array.map(fun b -> Trigger.GamepadButton(d.PlayerIndex, b))

        emit(doBuild pressed released))

    {
      new IDisposable with
        member _.Dispose() =
          subKey.Dispose()
          subMouse.Dispose()
          subGamepad.Dispose()
    }
