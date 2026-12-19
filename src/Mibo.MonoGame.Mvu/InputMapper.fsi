namespace Mibo.Input

open Mibo.Elmish

module InputMapper =
  /// <summary>
  /// Elmish subscription that builds an <see cref="T:Mibo.Input.ActionState`1"/> from
  /// the registered <see cref="T:Mibo.Input.IInput"/> observables and the supplied map.
  /// Backend-neutral apart from the "is key down" poller, which reads MonoGame state.
  /// </summary>
  val subscribe:
    getMap: (unit -> InputMap<'Action>) ->
    toMsg: (ActionState<'Action> -> 'Msg) ->
    ctx: GameContext ->
      Sub<'Msg>
      when 'Action: comparison

  /// <summary>
  /// Elmish subscription variant for a fixed (non-changing) InputMap.
  /// </summary>
  val subscribeStatic:
    map: InputMap<'Action> ->
    toMsg: (ActionState<'Action> -> 'Msg) ->
    ctx: GameContext ->
      Sub<'Msg>
      when 'Action: comparison
