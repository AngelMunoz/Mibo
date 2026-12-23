namespace Mibo.Input

open System
open System.Collections.Generic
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
/// Service interface for input mapping. The contract lives in Core; the shared
/// implementation reads held state through <see cref="T:Mibo.Input.IInput"/>
/// to evaluate whether each <see cref="T:Mibo.Input.Trigger"/> is held.
/// </summary>
type IInputMapper<'Action when 'Action: comparison> =
  abstract CurrentState: ActionState<'Action>
  abstract Update: unit -> unit

type InputMapperState<'Action when 'Action: comparison> = {
  mutable Map: InputMap<'Action>
  mutable LookupMap: InputMap<'Action>
  TriggerLookup: Dictionary<Trigger, 'Action list>
  ComboStates: Dictionary<Set<KeyCode>, bool>
  mutable HeldActions: HashSet<'Action>
  mutable HeldScratch: HashSet<'Action>
  StartedScratch: HashSet<'Action>
  ReleasedScratch: HashSet<'Action>
  HeldTriggersScratch: HashSet<Trigger>
  IsKeyDown: KeyCode -> bool
  IsMouseButtonDown: MouseButtonCode -> bool
  IsGamepadButtonDown: int -> GamepadButtonCode -> bool
  mutable State: ActionState<'Action>
}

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

  let createLookup(map: InputMap<'Action>) =
    let lookup = Dictionary<Trigger, 'Action list>(HashIdentity.Structural)

    for kv in map.TriggerToActions do
      lookup.[kv.Key] <- kv.Value

    lookup

  let toSet<'T when 'T: comparison>(source: HashSet<'T>) : Set<'T> =
    if source.Count = 0 then
      Set.empty
    else
      let mutable acc = Set.empty

      for item in source do
        acc <- acc.Add item

      acc

  let toValues<'Action when 'Action: comparison>
    (held: HashSet<'Action>)
    : Map<'Action, float32> =
    if held.Count = 0 then
      Map.empty
    else
      let mutable acc = Map.empty

      for action in held do
        acc <- Map.add action 1.0f acc

      acc

  let private updateCore
    (
      state: InputMapperState<'Action>,
      pressed: Trigger[],
      released: Trigger[],
      deriveEdgesFromHeld: bool
    ) : ActionState<'Action> =
    let map = state.Map

    let lookup =
      if obj.ReferenceEquals(map, state.LookupMap) then
        state.TriggerLookup
      else
        state.LookupMap <- map
        state.TriggerLookup.Clear()

        for kv in map.TriggerToActions do
          state.TriggerLookup.[kv.Key] <- kv.Value

        state.TriggerLookup

    let prevHeld = state.HeldActions
    let comboStates = state.ComboStates
    let started = state.StartedScratch
    let releasedSet = state.ReleasedScratch
    let held = state.HeldScratch
    let heldTriggers = state.HeldTriggersScratch

    started.Clear()
    releasedSet.Clear()
    held.Clear()
    heldTriggers.Clear()

    let startIfNew(a: 'Action) =
      if not(prevHeld.Contains a) then
        started.Add a |> ignore

    for kv in lookup do
      let isDown =
        match kv.Key with
        | Key k -> state.IsKeyDown k
        | KeyCombo keys -> keys |> Set.forall state.IsKeyDown
        | MouseButton b -> state.IsMouseButtonDown b
        | GamepadButton(p, b) -> state.IsGamepadButtonDown p b

      if isDown then
        heldTriggers.Add kv.Key |> ignore

        for a in kv.Value do
          held.Add a |> ignore

      if not deriveEdgesFromHeld then
        match kv.Key with
        | KeyCombo keys ->
          let wasHeld =
            match comboStates.TryGetValue keys with
            | true, wasDown -> wasDown
            | _ -> false

          comboStates.[keys] <- isDown

          if isDown && not wasHeld then
            for a in kv.Value do
              startIfNew a
          elif not isDown && wasHeld then
            for a in kv.Value do
              releasedSet.Add a |> ignore
        | _ -> ()

    if deriveEdgesFromHeld then
      for a in held do
        startIfNew a

      for a in prevHeld do
        if not(held.Contains a) then
          releasedSet.Add a |> ignore
    else
      for t in pressed do
        match lookup.TryGetValue t with
        | true, actions ->
          for a in actions do
            startIfNew a
        | _ -> ()

      for t in released do
        match lookup.TryGetValue t with
        | true, actions ->
          for a in actions do
            releasedSet.Add a |> ignore
        | _ -> ()

      releasedSet.ExceptWith(held)

    let next = {
      Held = toSet held
      Started = toSet started
      Released = toSet releasedSet
      Values = toValues held
      HeldTriggers = toSet heldTriggers
    }

    state.HeldActions <- held
    state.HeldScratch <- prevHeld
    state.State <- next
    next

  let update
    (state: InputMapperState<'Action>, pressed: Trigger[], released: Trigger[])
    : ActionState<'Action> =
    updateCore(state, pressed, released, false)

  let createState
    (input: IInput, initialMap: InputMap<'Action>)
    : InputMapperState<'Action> = {
    Map = initialMap
    LookupMap = initialMap
    TriggerLookup = createLookup initialMap
    ComboStates = Dictionary<Set<KeyCode>, bool>(HashIdentity.Structural)
    HeldActions = HashSet<'Action>(HashIdentity.Structural)
    HeldScratch = HashSet<'Action>(HashIdentity.Structural)
    StartedScratch = HashSet<'Action>(HashIdentity.Structural)
    ReleasedScratch = HashSet<'Action>(HashIdentity.Structural)
    HeldTriggersScratch = HashSet<Trigger>(HashIdentity.Structural)
    IsKeyDown = fun key -> input.IsKeyDown key
    IsMouseButtonDown = fun button -> input.IsMouseButtonDown button
    IsGamepadButtonDown =
      fun player button -> input.IsGamepadButtonDown(player, button)
    State = ActionState.empty
  }

  let internal attachDeltas
    (
      getMap: unit -> InputMap<'Action>,
      ctx: GameContext,
      emit: ActionState<'Action> -> unit
    ) : IDisposable =
    let input = Input.getService ctx
    let state = createState(input, getMap())

    let doBuild (pressed: Trigger[]) (released: Trigger[]) =
      state.Map <- getMap()
      let next = update(state, pressed, released)
      emit next

    let subKey: IDisposable =
      input.KeyboardDelta.Subscribe(fun (d: KeyboardDelta) ->
        if d.Pressed.Length > 0 || d.Released.Length > 0 then
          let pressed = d.Pressed |> Array.map Key
          let released = d.Released |> Array.map Key
          doBuild pressed released)

    let subMouse: IDisposable =
      input.MouseDelta.Subscribe(fun (d: MouseDelta) ->
        if d.Buttons.Pressed.Length > 0 || d.Buttons.Released.Length > 0 then
          let pressed = d.Buttons.Pressed |> Array.map Trigger.MouseButton
          let released = d.Buttons.Released |> Array.map Trigger.MouseButton
          doBuild pressed released)

    let subGamepad: IDisposable =
      input.GamepadDelta.Subscribe(fun (d: GamepadDelta) ->
        if d.Buttons.Pressed.Length > 0 || d.Buttons.Released.Length > 0 then
          let pressed =
            d.Buttons.Pressed
            |> Array.map(fun b -> Trigger.GamepadButton(d.PlayerIndex, b))

          let released =
            d.Buttons.Released
            |> Array.map(fun b -> Trigger.GamepadButton(d.PlayerIndex, b))

          doBuild pressed released)

    {
      new IDisposable with
        member _.Dispose() =
          subKey.Dispose()
          subMouse.Dispose()
          subGamepad.Dispose()
    }

  let internal createService
    (input: IInput, initialMap: InputMap<'Action>)
    : IInputMapper<'Action> =
    let state = createState(input, initialMap)

    {
      new IInputMapper<'Action> with
        member _.CurrentState = state.State

        member _.Update() =
          updateCore(state, Array.empty<Trigger>, Array.empty<Trigger>, true)
          |> ignore
    }
