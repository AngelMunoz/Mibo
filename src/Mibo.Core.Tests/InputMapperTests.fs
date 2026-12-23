module Mibo.Core.Tests.InputMapper

open Expecto
open Mibo.Input

type Action =
  | MoveUp
  | MoveDown
  | Jump

/// A minimal state builder for the merge tests — the merge is pure, so
/// the tests build states directly.
let private state
  (started: Action list)
  (released: Action list)
  (held: Action list)
  : ActionState<Action> = {
  Started = Set.ofList started
  Released = Set.ofList released
  Held = Set.ofList held
  Values = held |> List.map(fun a -> a, 1.0f) |> Map.ofList
  HeldTriggers = Set.empty
}

[<Tests>]
let tests =
  testList "InputMapper.mergeEdges" [
    testCase "edges accumulate across merges"
    <| fun _ ->
      // A key press, then a mouse-move build (empty edges) between two
      // consumptions: the press's Started must survive the merge.
      let afterPress =
        ActionState.mergeEdges ActionState.empty (state [ Jump ] [] [ Jump ])

      let afterMouseMove =
        ActionState.mergeEdges afterPress (state [] [] [ Jump ])

      Expect.contains
        afterMouseMove.Started
        Jump
        "the press edge survives the empty build"

      Expect.contains afterMouseMove.Held Jump "held stays"

    testCase "Held/Values stay last-wins"
    <| fun _ ->
      let current = state [] [] [ MoveUp ]

      let incoming = state [] [] [ MoveDown ]

      let merged = ActionState.mergeEdges current incoming

      Expect.isFalse
        (merged.Held.Contains MoveUp)
        "held comes from the incoming state"

      Expect.contains merged.Held MoveDown "held is the current truth"

      Expect.isFalse
        (merged.Values.ContainsKey MoveUp)
        "values come from the incoming state"

    testCase "clearing with nextFrame empties the edges for the next merge"
    <| fun _ ->
      // The consumption cycle: merge → read → clear → the next merge
      // starts from an empty edge set.
      let consumed =
        ActionState.mergeEdges ActionState.empty (state [ Jump ] [ MoveUp ] [])
        |> ActionState.nextFrame

      let merged = ActionState.mergeEdges consumed (state [] [] [])

      Expect.isEmpty merged.Started "cleared edges do not re-appear"
      Expect.isEmpty merged.Released "cleared edges do not re-appear"

    testCase "a fast tap keeps both edges of the same action"
    <| fun _ ->
      // Press and release between two consumptions: both edges must be
      // observable so an add/subtract consumer nets zero.
      let merged =
        ActionState.mergeEdges
          (state [ Jump ] [] [ Jump ])
          (state [] [ Jump ] [])

      Expect.contains merged.Started Jump "the press edge is kept"

      Expect.contains merged.Released Jump "the release edge is kept"

    testCase "merging into an empty state is the incoming state's edges"
    <| fun _ ->
      let merged =
        ActionState.mergeEdges
          ActionState.empty
          (state [ MoveUp ] [ MoveDown ] [])

      Expect.equal
        merged.Started
        (Set.ofList [ MoveUp ])
        "started is exactly the incoming edge"

      Expect.equal
        merged.Released
        (Set.ofList [ MoveDown ])
        "released is exactly the incoming edge"
  ]

let private emptyEvent<'T>() = {
  new System.IObservable<'T> with
    member _.Subscribe _ = {
      new System.IDisposable with
        member _.Dispose() = ()
    }
}

type private FakeInput() =
  let keys = System.Collections.Generic.HashSet<KeyCode>()
  let mouseButtons = System.Collections.Generic.HashSet<MouseButtonCode>()

  let gamepadButtons =
    System.Collections.Generic.HashSet<struct (int * GamepadButtonCode)>()

  member _.SetKey(key: KeyCode, isDown: bool) =
    if isDown then
      keys.Add key |> ignore
    else
      keys.Remove key |> ignore

  member _.SetMouse(btn: MouseButtonCode, isDown: bool) =
    if isDown then
      mouseButtons.Add btn |> ignore
    else
      mouseButtons.Remove btn |> ignore

  member _.SetGamepad(player: int, btn: GamepadButtonCode, isDown: bool) =
    if isDown then
      gamepadButtons.Add(struct (player, btn)) |> ignore
    else
      gamepadButtons.Remove(struct (player, btn)) |> ignore

  interface IInput with
    member _.KeyboardDelta = emptyEvent()
    member _.MouseDelta = emptyEvent()
    member _.TouchDelta = emptyEvent()
    member _.GamepadDelta = emptyEvent()
    member _.GamepadConnection = emptyEvent()
    member _.GestureDelta = emptyEvent()
    member _.IsKeyDown key = keys.Contains key
    member _.IsMouseButtonDown btn = mouseButtons.Contains btn

    member _.IsGamepadButtonDown(player, btn) =
      gamepadButtons.Contains(struct (player, btn))

    member _.Poll() = ()
    member _.SetMouseCapture _ = ()

[<Tests>]
let servicePollingTests =
  testList "InputMapper.createService" [
    testCase "derives Started/Held/Released for Key triggers"
    <| fun _ ->
      let input = FakeInput()
      let map = InputMap.empty |> InputMap.key Jump KeyCode.Space
      let mapper = InputMapper.createService(input, map)

      input.SetKey(KeyCode.Space, true)
      mapper.Update()
      Expect.contains mapper.CurrentState.Started Jump "key press starts"
      Expect.contains mapper.CurrentState.Held Jump "key press is held"
      Expect.isEmpty mapper.CurrentState.Released "no release on press"

      mapper.Update()
      Expect.isEmpty mapper.CurrentState.Started "held tick has no Started"
      Expect.contains mapper.CurrentState.Held Jump "still held"
      Expect.isEmpty mapper.CurrentState.Released "still not released"

      input.SetKey(KeyCode.Space, false)
      mapper.Update()
      Expect.isEmpty mapper.CurrentState.Started "release tick has no Started"
      Expect.isEmpty mapper.CurrentState.Held "no longer held"
      Expect.contains mapper.CurrentState.Released Jump "key release emits edge"

    testCase "derives Started/Held/Released for MouseButton triggers"
    <| fun _ ->
      let input = FakeInput()
      let map = InputMap.empty |> InputMap.mouse Jump MouseButtonCode.Left
      let mapper = InputMapper.createService(input, map)

      input.SetMouse(MouseButtonCode.Left, true)
      mapper.Update()
      Expect.contains mapper.CurrentState.Started Jump "mouse press starts"
      Expect.contains mapper.CurrentState.Held Jump "mouse press is held"

      input.SetMouse(MouseButtonCode.Left, false)
      mapper.Update()

      Expect.contains
        mapper.CurrentState.Released
        Jump
        "mouse release emits edge"

    testCase "derives Started/Held/Released for GamepadButton triggers"
    <| fun _ ->
      let input = FakeInput()

      let map =
        InputMap.empty
        |> InputMap.gamepadButton Jump 0 GamepadButtonCode.FaceDown

      let mapper = InputMapper.createService(input, map)

      input.SetGamepad(0, GamepadButtonCode.FaceDown, true)
      mapper.Update()
      Expect.contains mapper.CurrentState.Started Jump "gamepad press starts"
      Expect.contains mapper.CurrentState.Held Jump "gamepad press is held"

      input.SetGamepad(0, GamepadButtonCode.FaceDown, false)
      mapper.Update()

      Expect.contains
        mapper.CurrentState.Released
        Jump
        "gamepad release emits edge"

    testCase "derives Started/Held/Released for KeyCombo triggers"
    <| fun _ ->
      let input = FakeInput()

      let map =
        InputMap.empty
        |> InputMap.keyCombo
          Jump
          (Set.ofList [ KeyCode.LeftControl; KeyCode.S ])

      let mapper = InputMapper.createService(input, map)

      input.SetKey(KeyCode.LeftControl, true)
      mapper.Update()
      Expect.isEmpty mapper.CurrentState.Started "partial combo does not start"
      Expect.isEmpty mapper.CurrentState.Held "partial combo is not held"

      input.SetKey(KeyCode.S, true)
      mapper.Update()
      Expect.contains mapper.CurrentState.Started Jump "full combo starts"
      Expect.contains mapper.CurrentState.Held Jump "full combo is held"

      input.SetKey(KeyCode.S, false)
      mapper.Update()

      Expect.contains
        mapper.CurrentState.Released
        Jump
        "breaking combo emits release"

    testCase "multi-trigger binding stays held without duplicate edges"
    <| fun _ ->
      let input = FakeInput()

      let map =
        InputMap.empty
        |> InputMap.key Jump KeyCode.Space
        |> InputMap.mouse Jump MouseButtonCode.Left

      let mapper = InputMapper.createService(input, map)

      input.SetKey(KeyCode.Space, true)
      mapper.Update()
      Expect.contains mapper.CurrentState.Started Jump "first trigger starts"

      input.SetMouse(MouseButtonCode.Left, true)
      mapper.Update()

      Expect.isEmpty
        mapper.CurrentState.Started
        "second trigger while held does not re-start"

      Expect.contains mapper.CurrentState.Held Jump "remains held"

      input.SetKey(KeyCode.Space, false)
      mapper.Update()

      Expect.isEmpty
        mapper.CurrentState.Released
        "releasing one trigger while another is held does not release"

      Expect.contains mapper.CurrentState.Held Jump "still held by mouse"

      input.SetMouse(MouseButtonCode.Left, false)
      mapper.Update()

      Expect.contains
        mapper.CurrentState.Released
        Jump
        "releasing last trigger emits release"

      Expect.isEmpty mapper.CurrentState.Held "no longer held"
  ]
