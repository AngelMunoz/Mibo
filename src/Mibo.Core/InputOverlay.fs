namespace Mibo.Input

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Numerics
open System.Threading

[<NoComparison>]
[<Struct>]
type internal InputOverlayOp =
  | KeyDown of key: KeyCode
  | KeyUp of key: KeyCode
  | KeyTap of key: KeyCode
  | MouseMove of x: float32 * y: float32
  | MouseDown of button: MouseButtonCode
  | MouseUp of button: MouseButtonCode
  | MouseClick of
    button: MouseButtonCode *
    clickX: float32 voption *
    clickY: float32 voption
  | MouseScroll of deltaX: float32 * deltaY: float32
  | GamepadDown of slot: int * gamepadButton: GamepadButtonCode
  | GamepadUp of slot: int * gamepadButton: GamepadButtonCode
  | GamepadAxis of slot: int * analog: GamepadAnalog
  | ReleaseAll

type internal InputOverlay =
  inherit IInput
  inherit IDisposable
  abstract TryEnqueue: ops: InputOverlayOp[] -> bool
  abstract PendingCount: int
  abstract MaxPendingInputs: int

type InputOverlayState = {
  Inner: IInput
  Capacity: int
  KeyboardDelta: Event<KeyboardDelta>
  MouseDelta: Event<MouseDelta>
  TouchDelta: Event<TouchDelta>
  GamepadDelta: Event<GamepadDelta>
  GamepadConnection: Event<GamepadConnection>
  GestureDelta: Event<GestureDelta>
  Queue: ConcurrentQueue<InputOverlayOp>
  Pending: int ref
  Disposed: int ref
  Keys: HashSet<KeyCode>
  MouseButtons: HashSet<MouseButtonCode>
  GamepadButtons: HashSet<GamepadButtonCode>[]
  GamepadAnalog: GamepadAnalog[]
  MousePosition: Vector2 ref
  PendingKeyReleases: HashSet<KeyCode>
  PendingMouseReleases: HashSet<MouseButtonCode>
  Subscriptions: ResizeArray<IDisposable>
  Gate: obj
}

type GamepadChange = {
  Slot: int
  Pressed: GamepadButtonCode[]
  Released: GamepadButtonCode[]
}

module InputOverlay =

  let zeroAnalog: GamepadAnalog = {
    LeftThumbstick = Vector2.Zero
    RightThumbstick = Vector2.Zero
    LeftTrigger = 0f
    RightTrigger = 0f
  }

  let emptyKeys = Array.empty<KeyCode>
  let emptyMouseButtons = Array.empty<MouseButtonCode>
  let emptyGamepadButtons = Array.empty<GamepadButtonCode>

  let triggerKeyboard
    (state: InputOverlayState, pressed: KeyCode[], released: KeyCode[])
    =
    state.KeyboardDelta.Trigger {
      Pressed = pressed
      Released = released
    }

  let triggerMouseButtons
    (
      state: InputOverlayState,
      pressed: MouseButtonCode[],
      released: MouseButtonCode[]
    ) =
    state.MouseDelta.Trigger {
      Position = state.MousePosition.contents
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = pressed
        Released = released
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let moveMouseTo(state: InputOverlayState, position: Vector2) =
    let positionDelta = position - state.MousePosition.contents
    state.MousePosition.contents <- position

    state.MouseDelta.Trigger {
      Position = position
      PositionDelta = positionDelta
      Buttons = {
        Pressed = emptyMouseButtons
        Released = emptyMouseButtons
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let triggerMouseScroll
    (state: InputOverlayState, deltaX: float32, deltaY: float32)
    =
    state.MouseDelta.Trigger {
      Position = state.MousePosition.contents
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = emptyMouseButtons
        Released = emptyMouseButtons
      }
      ScrollDelta = deltaY
      ScrollDeltaV = Vector2(deltaX, deltaY)
    }

  let triggerGamepad(state: InputOverlayState, change: GamepadChange) =
    state.GamepadDelta.Trigger {
      PlayerIndex = change.Slot
      Buttons = {
        Pressed = change.Pressed
        Released = change.Released
      }
      Analog = state.GamepadAnalog[change.Slot]
    }

  let applyPendingReleases(state: InputOverlayState) =
    if state.PendingKeyReleases.Count > 0 then
      let released = ResizeArray<KeyCode>(state.PendingKeyReleases.Count)

      for key in state.PendingKeyReleases do
        if state.Keys.Remove key then
          released.Add key

      state.PendingKeyReleases.Clear()

      if released.Count > 0 then
        triggerKeyboard(state, emptyKeys, released.ToArray())

    if state.PendingMouseReleases.Count > 0 then
      let released =
        ResizeArray<MouseButtonCode>(state.PendingMouseReleases.Count)

      for button in state.PendingMouseReleases do
        if state.MouseButtons.Remove button then
          released.Add button

      state.PendingMouseReleases.Clear()

      if released.Count > 0 then
        triggerMouseButtons(state, emptyMouseButtons, released.ToArray())

  let keyDown(state: InputOverlayState, key: KeyCode) =
    state.PendingKeyReleases.Remove key |> ignore

    if state.Keys.Add key then
      triggerKeyboard(state, [| key |], emptyKeys)

  let keyTap(state: InputOverlayState, key: KeyCode) =
    if state.Keys.Add key then
      state.PendingKeyReleases.Add key |> ignore
      triggerKeyboard(state, [| key |], emptyKeys)

  let keyUp(state: InputOverlayState, key: KeyCode) =
    state.PendingKeyReleases.Remove key |> ignore

    if state.Keys.Remove key then
      triggerKeyboard(state, emptyKeys, [| key |])

  let mouseDown(state: InputOverlayState, button: MouseButtonCode) =
    state.PendingMouseReleases.Remove button |> ignore

    if state.MouseButtons.Add button then
      triggerMouseButtons(state, [| button |], emptyMouseButtons)

  let mouseUp(state: InputOverlayState, button: MouseButtonCode) =
    state.PendingMouseReleases.Remove button |> ignore

    if state.MouseButtons.Remove button then
      triggerMouseButtons(state, emptyMouseButtons, [| button |])

  let mouseClick
    (
      state: InputOverlayState,
      button: MouseButtonCode,
      coordinates: float32 voption * float32 voption
    ) =
    let clickX, clickY = coordinates

    match clickX, clickY with
    | ValueNone, ValueNone -> ()
    | _ ->
      let x =
        match clickX with
        | ValueSome value -> value
        | ValueNone -> state.MousePosition.contents.X

      let y =
        match clickY with
        | ValueSome value -> value
        | ValueNone -> state.MousePosition.contents.Y

      moveMouseTo(state, Vector2(x, y))

    if state.MouseButtons.Add button then
      state.PendingMouseReleases.Add button |> ignore
      triggerMouseButtons(state, [| button |], emptyMouseButtons)

  let mouseScroll(state: InputOverlayState, deltaX: float32, deltaY: float32) =
    triggerMouseScroll(state, deltaX, deltaY)

  let gamepadDown
    (state: InputOverlayState, slot: int, gamepadButton: GamepadButtonCode)
    =
    if
      slot >= 0 && slot <= 3 && state.GamepadButtons[slot].Add gamepadButton
    then
      triggerGamepad(
        state,
        {
          Slot = slot
          Pressed = [| gamepadButton |]
          Released = emptyGamepadButtons
        }
      )

  let gamepadUp
    (state: InputOverlayState, slot: int, gamepadButton: GamepadButtonCode)
    =
    if
      slot >= 0 && slot <= 3 && state.GamepadButtons[slot].Remove gamepadButton
    then
      triggerGamepad(
        state,
        {
          Slot = slot
          Pressed = emptyGamepadButtons
          Released = [| gamepadButton |]
        }
      )

  let gamepadAxis(state: InputOverlayState, slot: int, analog: GamepadAnalog) =
    if slot >= 0 && slot <= 3 then
      state.GamepadAnalog[slot] <- analog

      triggerGamepad(
        state,
        {
          Slot = slot
          Pressed = emptyGamepadButtons
          Released = emptyGamepadButtons
        }
      )

  let releaseAll(state: InputOverlayState) =
    let releasedKeys =
      if state.Keys.Count > 0 then
        Seq.toArray state.Keys
      else
        emptyKeys

    let releasedMouseButtons =
      if state.MouseButtons.Count > 0 then
        Seq.toArray state.MouseButtons
      else
        emptyMouseButtons

    let releasedGamepadButtons =
      Array.init 4 (fun slot ->
        if state.GamepadButtons[slot].Count > 0 then
          Seq.toArray state.GamepadButtons[slot]
        else
          emptyGamepadButtons)

    let analogChanged =
      Array.init 4 (fun slot -> state.GamepadAnalog[slot] <> zeroAnalog)

    state.Keys.Clear()
    state.MouseButtons.Clear()
    state.PendingKeyReleases.Clear()
    state.PendingMouseReleases.Clear()

    for slot = 0 to 3 do
      state.GamepadButtons[slot].Clear()
      state.GamepadAnalog[slot] <- zeroAnalog

    if releasedKeys.Length > 0 then
      triggerKeyboard(state, emptyKeys, releasedKeys)

    if releasedMouseButtons.Length > 0 then
      triggerMouseButtons(state, emptyMouseButtons, releasedMouseButtons)

    for slot = 0 to 3 do
      if releasedGamepadButtons[slot].Length > 0 || analogChanged[slot] then
        triggerGamepad(
          state,
          {
            Slot = slot
            Pressed = emptyGamepadButtons
            Released = releasedGamepadButtons[slot]
          }
        )

  let applyOp(state: InputOverlayState, op: InputOverlayOp) =
    match op with
    | KeyDown key -> keyDown(state, key)
    | KeyUp key -> keyUp(state, key)
    | KeyTap key -> keyTap(state, key)
    | MouseMove(x, y) -> moveMouseTo(state, Vector2(x, y))
    | MouseDown button -> mouseDown(state, button)
    | MouseUp button -> mouseUp(state, button)
    | MouseClick(button, clickX, clickY) ->
      mouseClick(state, button, (clickX, clickY))
    | MouseScroll(deltaX, deltaY) -> mouseScroll(state, deltaX, deltaY)
    | GamepadDown(slot, gamepadButton) ->
      gamepadDown(state, slot, gamepadButton)
    | GamepadUp(slot, gamepadButton) -> gamepadUp(state, slot, gamepadButton)
    | GamepadAxis(slot, analog) -> gamepadAxis(state, slot, analog)
    | ReleaseAll -> releaseAll state

  let poll(state: InputOverlayState) =
    if Volatile.Read(&state.Disposed.contents) = 0 then
      state.Inner.Poll()

      if Volatile.Read(&state.Disposed.contents) = 0 then
        applyPendingReleases state

        let mutable op = Unchecked.defaultof<InputOverlayOp>

        while state.Queue.TryDequeue(&op) do
          Interlocked.Decrement(&state.Pending.contents) |> ignore
          applyOp(state, op)

  let dispose(state: InputOverlayState) =
    if Interlocked.Exchange(&state.Disposed.contents, 1) = 0 then
      lock state.Gate (fun () ->
        for subscription in state.Subscriptions do
          subscription.Dispose()

        state.Queue.Clear()
        Interlocked.Exchange(&state.Pending.contents, 0) |> ignore
        state.Keys.Clear()
        state.MouseButtons.Clear()
        state.PendingKeyReleases.Clear()
        state.PendingMouseReleases.Clear()
        state.MousePosition.contents <- Vector2.Zero

        for slot = 0 to 3 do
          state.GamepadButtons[slot].Clear()
          state.GamepadAnalog[slot] <- zeroAnalog)

  let tryEnqueue(state: InputOverlayState, ops: InputOverlayOp[]) : bool =
    if isNull ops || ops.Length = 0 then
      false
    else
      lock state.Gate (fun () ->
        if Volatile.Read(&state.Disposed.contents) <> 0 then
          false
        else
          let count = ops.Length
          let mutable reserved = false
          let mutable retry = true

          while retry do
            let current = Volatile.Read(&state.Pending.contents)

            if count > state.Capacity - current then
              retry <- false
            elif
              Interlocked.CompareExchange(
                &state.Pending.contents,
                current + count,
                current
              )
                =
                current
            then
              reserved <- true
              retry <- false

          if reserved then
            for i = 0 to count - 1 do
              state.Queue.Enqueue ops[i]

            true
          else
            false)

  let pendingCount(state: InputOverlayState) =
    Volatile.Read(&state.Pending.contents)

  let maxPendingInputs(state: InputOverlayState) = state.Capacity

  let isKeyDown(state: InputOverlayState, key: KeyCode) =
    state.Inner.IsKeyDown key || state.Keys.Contains key

  let isMouseButtonDown(state: InputOverlayState, button: MouseButtonCode) =
    state.Inner.IsMouseButtonDown button || state.MouseButtons.Contains button

  let isGamepadButtonDown
    (state: InputOverlayState, player: int, button: GamepadButtonCode)
    =
    if player < 0 || player > 3 then
      false
    else
      state.Inner.IsGamepadButtonDown(player, button)
      || state.GamepadButtons[player].Contains button

  let setMouseCapture(state: InputOverlayState, capture: MouseCapture) =
    state.Inner.SetMouseCapture capture

  let keyboardDelta(state: InputOverlayState) = state.KeyboardDelta.Publish
  let mouseDelta(state: InputOverlayState) = state.MouseDelta.Publish
  let touchDelta(state: InputOverlayState) = state.TouchDelta.Publish
  let gamepadDelta(state: InputOverlayState) = state.GamepadDelta.Publish

  let gamepadConnection(state: InputOverlayState) =
    state.GamepadConnection.Publish

  let gestureDelta(state: InputOverlayState) = state.GestureDelta.Publish

  let create(inner: IInput, maxPending: int) : InputOverlay =
    let capacity = max 1 maxPending

    let state: InputOverlayState = {
      Inner = inner
      Capacity = capacity
      KeyboardDelta = Event<KeyboardDelta>()
      MouseDelta = Event<MouseDelta>()
      TouchDelta = Event<TouchDelta>()
      GamepadDelta = Event<GamepadDelta>()
      GamepadConnection = Event<GamepadConnection>()
      GestureDelta = Event<GestureDelta>()
      Queue = ConcurrentQueue<InputOverlayOp>()
      Pending = ref 0
      Disposed = ref 0
      Keys = HashSet<KeyCode>()
      MouseButtons = HashSet<MouseButtonCode>()
      GamepadButtons = Array.init 4 (fun _ -> HashSet<GamepadButtonCode>())
      GamepadAnalog = Array.create 4 zeroAnalog
      MousePosition = ref Vector2.Zero
      PendingKeyReleases = HashSet<KeyCode>()
      PendingMouseReleases = HashSet<MouseButtonCode>()
      Subscriptions = ResizeArray<IDisposable>()
      Gate = obj()
    }

    state.Subscriptions.Add(
      inner.KeyboardDelta.Subscribe(fun delta ->
        state.KeyboardDelta.Trigger delta)
    )

    state.Subscriptions.Add(
      inner.MouseDelta.Subscribe(fun delta -> state.MouseDelta.Trigger delta)
    )

    state.Subscriptions.Add(
      inner.TouchDelta.Subscribe(fun delta -> state.TouchDelta.Trigger delta)
    )

    state.Subscriptions.Add(
      inner.GamepadDelta.Subscribe(fun delta ->
        state.GamepadDelta.Trigger delta)
    )

    state.Subscriptions.Add(
      inner.GamepadConnection.Subscribe(fun delta ->
        state.GamepadConnection.Trigger delta)
    )

    state.Subscriptions.Add(
      inner.GestureDelta.Subscribe(fun delta ->
        state.GestureDelta.Trigger delta)
    )

    {
      new InputOverlay with
        member _.TryEnqueue ops = tryEnqueue(state, ops)
        member _.PendingCount = pendingCount state
        member _.MaxPendingInputs = maxPendingInputs state
        member _.Poll() = poll state
        member _.SetMouseCapture capture = setMouseCapture(state, capture)
        member _.IsKeyDown key = isKeyDown(state, key)

        member _.IsMouseButtonDown button = isMouseButtonDown(state, button)

        member _.IsGamepadButtonDown(player, button) =
          isGamepadButtonDown(state, player, button)

        member _.KeyboardDelta = keyboardDelta state
        member _.MouseDelta = mouseDelta state
        member _.TouchDelta = touchDelta state
        member _.GamepadDelta = gamepadDelta state
        member _.GamepadConnection = gamepadConnection state
        member _.GestureDelta = gestureDelta state

        member _.Dispose() = dispose state
    }
