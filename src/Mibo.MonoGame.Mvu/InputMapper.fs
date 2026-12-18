namespace Mibo.Input

open Mibo.Elmish

// The MVU input mapping surface for the MonoGame backend. The runtime-neutral
// delta-attachment and polling logic lives in Mibo.Core (module
// InputMapperDeltas); the adaptive counterparts live in Mibo.MonoGame.Adaptive.
// All members keep their home in the Mibo.Input.InputMapper module.

module InputMapper =

  /// <summary>
  /// Elmish subscription that builds an <see cref="T:Mibo.Input.ActionState`1"/> from
  /// the registered <see cref="T:Mibo.Input.IInput"/> observables and the supplied map.
  /// </summary>
  let subscribe
    (getMap: unit -> InputMap<'Action>)
    (toMsg: ActionState<'Action> -> 'Msg)
    (ctx: GameContext)
    : Sub<'Msg> =
    let subId = SubId.ofString "Mibo/Input/InputMapper/subscribe"

    let subscribeFn(dispatch: Dispatch<'Msg>) =
      InputMapperDeltas.attachDeltas getMap ctx (fun state ->
        dispatch(toMsg state))

    Sub.Active(subId, subscribeFn)

  /// <summary>
  /// Elmish subscription variant for a fixed (non-changing) InputMap.
  /// </summary>
  let subscribeStatic
    (map: InputMap<'Action>)
    (toMsg: ActionState<'Action> -> 'Msg)
    (ctx: GameContext)
    : Sub<'Msg> =
    subscribe (fun () -> map) toMsg ctx
