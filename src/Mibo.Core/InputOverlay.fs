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
  | MouseMoveDelta of dx: float32 * dy: float32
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
  ScrollScale: float32
  ZeroAnalog: GamepadAnalog
  KeyboardDelta: Event<KeyboardDelta>
  MouseDelta: Event<MouseDelta>
  TouchDelta: Event<TouchDelta>
  GamepadDelta: Event<GamepadDelta>
  GamepadConnection: Event<GamepadConnection>
  GestureDelta: Event<GestureDelta>
  Queue: ConcurrentQueue<InputOverlayOp>
  mutable Pending: int
  mutable Disposed: int
  Keys: HashSet<KeyCode>
  MouseButtons: HashSet<MouseButtonCode>
  GamepadButtons: HashSet<GamepadButtonCode>[]
  GamepadAnalog: GamepadAnalog[]
  mutable MousePosition: Vector2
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

  let inline triggerKeyboard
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
      Position = state.MousePosition
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = pressed
        Released = released
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let triggerMouseMove
    (state: InputOverlayState, position: Vector2, positionDelta: Vector2)
    =
    state.MousePosition <- position

    state.MouseDelta.Trigger {
      Position = position
      PositionDelta = positionDelta
      Buttons = {
        Pressed = Array.empty<MouseButtonCode>
        Released = Array.empty<MouseButtonCode>
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let inline moveMouseTo(state: InputOverlayState, position: Vector2) =
    triggerMouseMove(state, position, position - state.MousePosition)

  let inline moveMouseBy(state: InputOverlayState, delta: Vector2) =
    triggerMouseMove(state, state.MousePosition + delta, delta)

  let triggerMouseScroll
    (state: InputOverlayState, deltaX: float32, deltaY: float32)
    =
    let scaledX = deltaX * state.ScrollScale
    let scaledY = deltaY * state.ScrollScale

    state.MouseDelta.Trigger {
      Position = state.MousePosition
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = Array.empty<MouseButtonCode>
        Released = Array.empty<MouseButtonCode>
      }
      ScrollDelta = scaledY
      ScrollDeltaV = Vector2(scaledX, scaledY)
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
        triggerKeyboard(state, Array.empty<KeyCode>, released.ToArray())

    if state.PendingMouseReleases.Count > 0 then
      let released =
        ResizeArray<MouseButtonCode>(state.PendingMouseReleases.Count)

      for button in state.PendingMouseReleases do
        if state.MouseButtons.Remove button then
          released.Add button

      state.PendingMouseReleases.Clear()

      if released.Count > 0 then
        triggerMouseButtons(
          state,
          Array.empty<MouseButtonCode>,
          released.ToArray()
        )

  let keyDown(state: InputOverlayState, key: KeyCode) =
    state.PendingKeyReleases.Remove key |> ignore

    if state.Keys.Add key then
      triggerKeyboard(state, [| key |], Array.empty<KeyCode>)

  let keyTap(state: InputOverlayState, key: KeyCode) =
    if state.Keys.Add key then
      state.PendingKeyReleases.Add key |> ignore
      triggerKeyboard(state, [| key |], Array.empty<KeyCode>)

  let keyUp(state: InputOverlayState, key: KeyCode) =
    state.PendingKeyReleases.Remove key |> ignore

    if state.Keys.Remove key then
      triggerKeyboard(state, Array.empty<KeyCode>, [| key |])

  let mouseDown(state: InputOverlayState, button: MouseButtonCode) =
    state.PendingMouseReleases.Remove button |> ignore

    if state.MouseButtons.Add button then
      triggerMouseButtons(state, [| button |], Array.empty<MouseButtonCode>)

  let mouseUp(state: InputOverlayState, button: MouseButtonCode) =
    state.PendingMouseReleases.Remove button |> ignore

    if state.MouseButtons.Remove button then
      triggerMouseButtons(state, Array.empty<MouseButtonCode>, [| button |])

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
        | ValueNone -> state.MousePosition.X

      let y =
        match clickY with
        | ValueSome value -> value
        | ValueNone -> state.MousePosition.Y

      moveMouseTo(state, Vector2(x, y))

    if state.MouseButtons.Add button then
      state.PendingMouseReleases.Add button |> ignore
      triggerMouseButtons(state, [| button |], Array.empty<MouseButtonCode>)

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
          Released = Array.empty<GamepadButtonCode>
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
          Pressed = Array.empty<GamepadButtonCode>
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
          Pressed = Array.empty<GamepadButtonCode>
          Released = Array.empty<GamepadButtonCode>
        }
      )

  let releaseAll(state: InputOverlayState) =
    let releasedKeys =
      if state.Keys.Count > 0 then
        Seq.toArray state.Keys
      else
        Array.empty<KeyCode>

    let releasedMouseButtons =
      if state.MouseButtons.Count > 0 then
        Seq.toArray state.MouseButtons
      else
        Array.empty<MouseButtonCode>

    let releasedGamepadButtons =
      Array.init 4 (fun slot ->
        if state.GamepadButtons[slot].Count > 0 then
          Seq.toArray state.GamepadButtons[slot]
        else
          Array.empty<GamepadButtonCode>)

    let analogChanged =
      Array.init 4 (fun slot -> state.GamepadAnalog[slot] <> state.ZeroAnalog)

    state.Keys.Clear()
    state.MouseButtons.Clear()
    state.PendingKeyReleases.Clear()
    state.PendingMouseReleases.Clear()

    for slot = 0 to 3 do
      state.GamepadButtons[slot].Clear()
      state.GamepadAnalog[slot] <- state.ZeroAnalog

    if releasedKeys.Length > 0 then
      triggerKeyboard(state, Array.empty<KeyCode>, releasedKeys)

    if releasedMouseButtons.Length > 0 then
      triggerMouseButtons(
        state,
        Array.empty<MouseButtonCode>,
        releasedMouseButtons
      )

    for slot = 0 to 3 do
      if releasedGamepadButtons[slot].Length > 0 || analogChanged[slot] then
        triggerGamepad(
          state,
          {
            Slot = slot
            Pressed = Array.empty<GamepadButtonCode>
            Released = releasedGamepadButtons[slot]
          }
        )

  let applyOp(state: InputOverlayState, op: InputOverlayOp) =
    match op with
    | KeyDown key -> keyDown(state, key)
    | KeyUp key -> keyUp(state, key)
    | KeyTap key -> keyTap(state, key)
    | MouseMove(x, y) -> moveMouseTo(state, Vector2(x, y))
    | MouseMoveDelta(dx, dy) -> moveMouseBy(state, Vector2(dx, dy))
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
    if Volatile.Read(&state.Disposed) = 0 then
      state.Inner.Poll()

      if Volatile.Read(&state.Disposed) = 0 then
        applyPendingReleases state

        let mutable op = Unchecked.defaultof<InputOverlayOp>

        while state.Queue.TryDequeue(&op) do
          Interlocked.Decrement(&state.Pending) |> ignore
          applyOp(state, op)

  let dispose(state: InputOverlayState) =
    if Interlocked.Exchange(&state.Disposed, 1) = 0 then
      lock state.Gate (fun () ->
        for subscription in state.Subscriptions do
          subscription.Dispose()

        state.Queue.Clear()
        Interlocked.Exchange(&state.Pending, 0) |> ignore
        state.Keys.Clear()
        state.MouseButtons.Clear()
        state.PendingKeyReleases.Clear()
        state.PendingMouseReleases.Clear()
        state.MousePosition <- Vector2.Zero

        for slot = 0 to 3 do
          state.GamepadButtons[slot].Clear()
          state.GamepadAnalog[slot] <- state.ZeroAnalog)

  let tryEnqueue(state: InputOverlayState, ops: InputOverlayOp[]) : bool =
    if isNull ops || ops.Length = 0 then
      false
    else
      lock state.Gate (fun () ->
        if Volatile.Read(&state.Disposed) <> 0 then
          false
        else
          let count = ops.Length
          let mutable reserved = false
          let mutable retry = true

          while retry do
            let current = Volatile.Read(&state.Pending)

            if count > state.Capacity - current then
              retry <- false
            elif
              Interlocked.CompareExchange(
                &state.Pending,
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

  let pendingCount(state: InputOverlayState) = Volatile.Read(&state.Pending)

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

  let createWithScrollScale
    (inner: IInput, maxPending: int, scrollScale: float32)
    : InputOverlay =
    let capacity = max 1 maxPending

    let normalizedScrollScale =
      if Single.IsFinite scrollScale && scrollScale > 0f then
        scrollScale
      else
        1f

    let zero = {
      LeftThumbstick = Vector2.Zero
      RightThumbstick = Vector2.Zero
      LeftTrigger = 0f
      RightTrigger = 0f
    }

    let state: InputOverlayState = {
      Inner = inner
      Capacity = capacity
      ScrollScale = normalizedScrollScale
      ZeroAnalog = zero
      KeyboardDelta = Event<KeyboardDelta>()
      MouseDelta = Event<MouseDelta>()
      TouchDelta = Event<TouchDelta>()
      GamepadDelta = Event<GamepadDelta>()
      GamepadConnection = Event<GamepadConnection>()
      GestureDelta = Event<GestureDelta>()
      Queue = ConcurrentQueue<InputOverlayOp>()
      Pending = 0
      Disposed = 0
      Keys = HashSet<KeyCode>()
      MouseButtons = HashSet<MouseButtonCode>()
      GamepadButtons = Array.init 4 (fun _ -> HashSet<GamepadButtonCode>())
      GamepadAnalog = Array.create 4 zero
      MousePosition = Vector2.Zero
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

        member _.KeyboardDelta = state.KeyboardDelta.Publish
        member _.MouseDelta = state.MouseDelta.Publish
        member _.TouchDelta = state.TouchDelta.Publish
        member _.GamepadDelta = state.GamepadDelta.Publish
        member _.GamepadConnection = state.GamepadConnection.Publish
        member _.GestureDelta = state.GestureDelta.Publish

        member _.Dispose() = dispose state
    }

  let create(inner: IInput, maxPending: int) : InputOverlay =
    createWithScrollScale(inner, maxPending, 1f)
