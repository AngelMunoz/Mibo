namespace Mibo.Input

open Microsoft.Xna.Framework.Input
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

  /// <summary>
  /// Creates the backend-specific <see cref="T:Mibo.Input.IInputMapper`1"/> service.
  /// Polls MonoGame state on each <c>Update()</c>. Registered into GameContext
  /// by the runtime host when <c>MonoGameProgram.withInputMapper</c> is set.
  /// </summary>
  val internal createService:
    initialMap: InputMap<'Action> -> IInputMapper<'Action>
      when 'Action: comparison
