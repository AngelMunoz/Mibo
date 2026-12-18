namespace Mibo.Input

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Numerics
open System.Threading

/// <summary>
/// One synthetic input operation for <see cref="T:Mibo.Input.InputOverlay"/>.
/// </summary>
/// <remarks>
/// <para>
/// Operations run in FIFO order on the next <c>Poll</c>. They change only
/// synthetic state and never change hardware state.
/// </para>
/// <para>
/// Struct union labels must be unique when their payload types differ. Click
/// coordinates use <c>clickX</c> and <c>clickY</c>. Gamepad button fields use
/// <c>gamepadButton</c>.
/// </para>
/// </remarks>
[<NoComparison>]
[<Struct>]
type internal InputOverlayOp =
  /// <summary>
  /// Holds a key. A later hold for the same key cancels its pending tap release.
  /// </summary>
  | KeyDown of key: KeyCode
  /// <summary>
  /// Releases a synthetically held key and cancels its pending tap release.
  /// </summary>
  | KeyUp of key: KeyCode
  /// <summary>
  /// Presses a key that is not synthetically held and releases it on the next
  /// <c>Poll</c>.
  /// </summary>
  | KeyTap of key: KeyCode
  /// <summary>Moves the synthetic mouse position and emits a move delta.</summary>
  | MouseMove of x: float32 * y: float32
  /// <summary>
  /// Holds a mouse button. A later hold for the same button cancels its pending
  /// click release.
  /// </summary>
  | MouseDown of button: MouseButtonCode
  /// <summary>
  /// Releases a synthetically held mouse button and cancels its pending click
  /// release.
  /// </summary>
  | MouseUp of button: MouseButtonCode
  /// <summary>
  /// Moves to the given coordinates, then presses a mouse button that is not
  /// synthetically held and releases it on the next <c>Poll</c>.
  /// </summary>
  /// <remarks>
  /// <c>ValueSome</c> sets a coordinate. <c>ValueNone</c> keeps the current
  /// coordinate. If both are <c>ValueNone</c>, the press uses the current
  /// synthetic position.
  /// </remarks>
  | MouseClick of
    button: MouseButtonCode *
    clickX: float32 voption *
    clickY: float32 voption
  /// <summary>Emits a scroll delta at the current synthetic mouse position.</summary>
  | MouseScroll of deltaX: float32 * deltaY: float32
  /// <summary>
  /// Holds a gamepad button in slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadDown of slot: int * gamepadButton: GamepadButtonCode
  /// <summary>
  /// Releases a gamepad button in slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadUp of slot: int * gamepadButton: GamepadButtonCode
  /// <summary>
  /// Replaces the synthetic analog state for slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadAxis of slot: int * analog: GamepadAnalog
  /// <summary>
  /// Releases all synthetic keys, mouse buttons, and gamepad buttons. It also
  /// zeroes all synthetic analog state and clears pending tap and click releases.
  /// </summary>
  | ReleaseAll

/// <summary>
/// Adds a bounded queue of synthetic input operations to an
/// <see cref="T:Mibo.Input.IInput"/>.
/// </summary>
/// <remarks>
/// <para>
/// <c>Poll</c> first polls the inner input source. It then applies pending tap
/// and click releases from the previous poll. Finally, it drains queued
/// operations in FIFO order. Synthetic deltas use the same observable streams
/// as hardware deltas. Held queries return the inner held state or the
/// synthetic held state. Delta streams stay per-source: subscribers can see
/// hardware and synthetic deltas in the same poll.
/// </para>
/// <para>
/// Synthetic state changes trigger a delta once per changed state. Tap and
/// click releases occur at the start of the next <c>Poll</c>. Queue reservation
/// uses a compare-and-swap loop. The game-thread <c>Poll</c> path takes no locks.
/// </para>
/// <para>
/// A poll applies all pending key tap releases as one <c>KeyboardDelta</c> and
/// all pending mouse click releases as one <c>MouseDelta</c>. <c>ReleaseAll</c>
/// emits one keyboard delta, one mouse delta, and at most one gamepad delta per
/// slot. A mouse click with coordinates emits a move delta before its press
/// delta.
/// </para>
/// </remarks>
type internal InputOverlay(inner: IInput, maxPending: int) =
  let capacity = max 1 maxPending

  let keyboardDelta = Event<KeyboardDelta>()
  let mouseDelta = Event<MouseDelta>()
  let touchDelta = Event<TouchDelta>()
  let gamepadDelta = Event<GamepadDelta>()
  let gamepadConnection = Event<GamepadConnection>()
  let gestureDelta = Event<GestureDelta>()

  let queue = ConcurrentQueue<InputOverlayOp>()
  let mutable pendingCount = 0
  let mutable disposed = 0

  let keys = HashSet<KeyCode>()
  let mouseButtons = HashSet<MouseButtonCode>()
  let gamepadButtons = Array.init 4 (fun _ -> HashSet<GamepadButtonCode>())

  let zeroAnalog: GamepadAnalog = {
    LeftThumbstick = Vector2.Zero
    RightThumbstick = Vector2.Zero
    LeftTrigger = 0f
    RightTrigger = 0f
  }

  let gamepadAnalog = Array.create 4 zeroAnalog
  let mutable mousePosition = Vector2.Zero
  let pendingKeyReleases = HashSet<KeyCode>()
  let pendingMouseReleases = HashSet<MouseButtonCode>()

  let emptyKeys = Array.empty<KeyCode>
  let emptyMouseButtons = Array.empty<MouseButtonCode>
  let emptyGamepadButtons = Array.empty<GamepadButtonCode>

  let subscriptions: IDisposable[] = [|
    inner.KeyboardDelta.Subscribe(fun (delta: KeyboardDelta) ->
      keyboardDelta.Trigger delta)
    inner.MouseDelta.Subscribe(fun (delta: MouseDelta) ->
      mouseDelta.Trigger delta)
    inner.TouchDelta.Subscribe(fun (delta: TouchDelta) ->
      touchDelta.Trigger delta)
    inner.GamepadDelta.Subscribe(fun (delta: GamepadDelta) ->
      gamepadDelta.Trigger delta)
    inner.GamepadConnection.Subscribe(fun (delta: GamepadConnection) ->
      gamepadConnection.Trigger delta)
    inner.GestureDelta.Subscribe(fun (delta: GestureDelta) ->
      gestureDelta.Trigger delta)
  |]

  let triggerKeyboard (pressed: KeyCode[]) (released: KeyCode[]) =
    keyboardDelta.Trigger {
      Pressed = pressed
      Released = released
    }

  let triggerMouseButtons
    (pressed: MouseButtonCode[])
    (released: MouseButtonCode[])
    =
    mouseDelta.Trigger {
      Position = mousePosition
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = pressed
        Released = released
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let moveMouseTo(position: Vector2) =
    let positionDelta = position - mousePosition
    mousePosition <- position

    mouseDelta.Trigger {
      Position = position
      PositionDelta = positionDelta
      Buttons = {
        Pressed = emptyMouseButtons
        Released = emptyMouseButtons
      }
      ScrollDelta = 0f
      ScrollDeltaV = Vector2.Zero
    }

  let triggerMouseScroll (deltaX: float32) (deltaY: float32) =
    mouseDelta.Trigger {
      Position = mousePosition
      PositionDelta = Vector2.Zero
      Buttons = {
        Pressed = emptyMouseButtons
        Released = emptyMouseButtons
      }
      ScrollDelta = deltaY
      ScrollDeltaV = Vector2(deltaX, deltaY)
    }

  let triggerGamepad
    (slot: int)
    (pressed: GamepadButtonCode[])
    (released: GamepadButtonCode[])
    =
    gamepadDelta.Trigger {
      PlayerIndex = slot
      Buttons = {
        Pressed = pressed
        Released = released
      }
      Analog = gamepadAnalog[slot]
    }

  let applyPendingReleases() =
    if pendingKeyReleases.Count > 0 then
      let released = ResizeArray<KeyCode>(pendingKeyReleases.Count)

      for key in pendingKeyReleases do
        if keys.Remove key then
          released.Add key

      pendingKeyReleases.Clear()

      if released.Count > 0 then
        triggerKeyboard emptyKeys (released.ToArray())

    if pendingMouseReleases.Count > 0 then
      let released = ResizeArray<MouseButtonCode>(pendingMouseReleases.Count)

      for button in pendingMouseReleases do
        if mouseButtons.Remove button then
          released.Add button

      pendingMouseReleases.Clear()

      if released.Count > 0 then
        triggerMouseButtons emptyMouseButtons (released.ToArray())

  let keyDown key =
    pendingKeyReleases.Remove key |> ignore

    if keys.Add key then
      triggerKeyboard [| key |] emptyKeys

  let keyTap key =
    if keys.Add key then
      pendingKeyReleases.Add key |> ignore
      triggerKeyboard [| key |] emptyKeys

  let keyUp key =
    pendingKeyReleases.Remove key |> ignore

    if keys.Remove key then
      triggerKeyboard emptyKeys [| key |]

  let mouseDown button =
    pendingMouseReleases.Remove button |> ignore

    if mouseButtons.Add button then
      triggerMouseButtons [| button |] emptyMouseButtons

  let mouseUp button =
    pendingMouseReleases.Remove button |> ignore

    if mouseButtons.Remove button then
      triggerMouseButtons emptyMouseButtons [| button |]

  let mouseClick button clickX clickY =
    match clickX, clickY with
    | ValueNone, ValueNone -> ()
    | _ ->
      let x =
        match clickX with
        | ValueSome value -> value
        | ValueNone -> mousePosition.X

      let y =
        match clickY with
        | ValueSome value -> value
        | ValueNone -> mousePosition.Y

      moveMouseTo(Vector2(x, y))

    if mouseButtons.Add button then
      pendingMouseReleases.Add button |> ignore
      triggerMouseButtons [| button |] emptyMouseButtons

  let mouseScroll deltaX deltaY = triggerMouseScroll deltaX deltaY

  let gamepadDown slot gamepadButton =
    if slot >= 0 && slot <= 3 && gamepadButtons[slot].Add gamepadButton then
      triggerGamepad slot [| gamepadButton |] emptyGamepadButtons

  let gamepadUp slot gamepadButton =
    if slot >= 0 && slot <= 3 && gamepadButtons[slot].Remove gamepadButton then
      triggerGamepad slot emptyGamepadButtons [| gamepadButton |]

  let gamepadAxis slot analog =
    if slot >= 0 && slot <= 3 then
      gamepadAnalog[slot] <- analog
      triggerGamepad slot emptyGamepadButtons emptyGamepadButtons

  let releaseAll() =
    let releasedKeys = if keys.Count > 0 then Seq.toArray keys else emptyKeys

    let releasedMouseButtons =
      if mouseButtons.Count > 0 then
        Seq.toArray mouseButtons
      else
        emptyMouseButtons

    let releasedGamepadButtons =
      Array.init 4 (fun slot ->
        if gamepadButtons[slot].Count > 0 then
          Seq.toArray gamepadButtons[slot]
        else
          emptyGamepadButtons)

    let analogChanged =
      Array.init 4 (fun slot -> gamepadAnalog[slot] <> zeroAnalog)

    keys.Clear()
    mouseButtons.Clear()
    pendingKeyReleases.Clear()
    pendingMouseReleases.Clear()

    for slot = 0 to 3 do
      gamepadButtons[slot].Clear()
      gamepadAnalog[slot] <- zeroAnalog

    if releasedKeys.Length > 0 then
      triggerKeyboard emptyKeys releasedKeys

    if releasedMouseButtons.Length > 0 then
      triggerMouseButtons emptyMouseButtons releasedMouseButtons

    for slot = 0 to 3 do
      if releasedGamepadButtons[slot].Length > 0 || analogChanged[slot] then
        triggerGamepad slot emptyGamepadButtons releasedGamepadButtons[slot]

  let applyOp op =
    match op with
    | KeyDown key -> keyDown key
    | KeyUp key -> keyUp key
    | KeyTap key -> keyTap key
    | MouseMove(x, y) -> moveMouseTo(Vector2(x, y))
    | MouseDown button -> mouseDown button
    | MouseUp button -> mouseUp button
    | MouseClick(button, clickX, clickY) -> mouseClick button clickX clickY
    | MouseScroll(deltaX, deltaY) -> mouseScroll deltaX deltaY
    | GamepadDown(slot, gamepadButton) -> gamepadDown slot gamepadButton
    | GamepadUp(slot, gamepadButton) -> gamepadUp slot gamepadButton
    | GamepadAxis(slot, analog) -> gamepadAxis slot analog
    | ReleaseAll -> releaseAll()

  let poll() =
    if Volatile.Read(&disposed) = 0 then
      inner.Poll()

      if Volatile.Read(&disposed) = 0 then
        applyPendingReleases()

        let mutable op = Unchecked.defaultof<InputOverlayOp>

        while queue.TryDequeue(&op) do
          Interlocked.Decrement(&pendingCount) |> ignore
          applyOp op

  let dispose() =
    if Interlocked.Exchange(&disposed, 1) = 0 then
      for subscription in subscriptions do
        subscription.Dispose()

      queue.Clear()
      Interlocked.Exchange(&pendingCount, 0) |> ignore
      keys.Clear()
      mouseButtons.Clear()
      pendingKeyReleases.Clear()
      pendingMouseReleases.Clear()
      mousePosition <- Vector2.Zero

      for slot = 0 to 3 do
        gamepadButtons[slot].Clear()
        gamepadAnalog[slot] <- zeroAnalog

  /// <summary>Reserves space and enqueues a batch, or rejects the whole batch.</summary>
  /// <param name="ops">Operations to enqueue.</param>
  /// <returns>
  /// <c>true</c> when all operations were enqueued. <c>false</c> when the batch
  /// is null, empty, too large for the available space, or the overlay is
  /// disposed.
  /// </returns>
  /// <remarks>
  /// The reservation is atomic and lock-free. The queue uses FIFO order. A
  /// failed call changes no queue state.
  /// </remarks>
  member _.TryEnqueue(ops: InputOverlayOp[]) : bool =
    if isNull ops || ops.Length = 0 || Volatile.Read(&disposed) <> 0 then
      false
    else
      let count = ops.Length
      let mutable reserved = false
      let mutable retry = true

      while retry do
        let current = Volatile.Read(&pendingCount)

        if count > capacity - current then
          retry <- false
        elif
          Interlocked.CompareExchange(&pendingCount, current + count, current) =
            current
        then
          reserved <- true
          retry <- false

      if reserved then
        for i = 0 to count - 1 do
          queue.Enqueue ops[i]

        true
      else
        false

  /// <summary>
  /// Number of reserved operations that no <c>Poll</c> has dequeued yet.
  /// </summary>
  member _.PendingCount = Volatile.Read(&pendingCount)

  /// <summary>Effective maximum pending operation count after normalization.</summary>
  member _.MaxPendingInputs = capacity

  /// <summary>
  /// Disposes inner subscriptions and clears the queue and synthetic state.
  /// </summary>
  /// <remarks>
  /// The method is idempotent. It does not emit release deltas. After disposal,
  /// <c>Poll</c> does nothing and <c>TryEnqueue</c> returns false.
  /// </remarks>
  member this.Dispose() = dispose()

  interface IInput with
    member _.Poll() = poll()
    member _.SetMouseCapture(capture) = inner.SetMouseCapture(capture)

    member _.IsKeyDown(key) =
      inner.IsKeyDown(key) || keys.Contains key

    member _.IsMouseButtonDown(button) =
      inner.IsMouseButtonDown(button) || mouseButtons.Contains button

    member _.IsGamepadButtonDown(player, button) =
      if player < 0 || player > 3 then
        false
      else
        inner.IsGamepadButtonDown(player, button)
        || gamepadButtons[player].Contains button

    member _.KeyboardDelta = keyboardDelta.Publish
    member _.MouseDelta = mouseDelta.Publish
    member _.TouchDelta = touchDelta.Publish
    member _.GamepadDelta = gamepadDelta.Publish
    member _.GamepadConnection = gamepadConnection.Publish
    member _.GestureDelta = gestureDelta.Publish

  interface IDisposable with
    member this.Dispose() = this.Dispose()
