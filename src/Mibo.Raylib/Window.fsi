namespace Mibo.Elmish

open Raylib_cs
open Mibo.Windowing

/// <summary>
/// The raylib <see cref="T:Mibo.Windowing.IWindow"/>: tracks the presentation
/// mode and drives the native window calls. Registered by the runtime hosts.
/// </summary>
type RaylibWindow =
  new: startupMode: WindowMode -> RaylibWindow
  /// <summary>
  /// Translates the window-management fields of a
  /// <see cref="T:Mibo.Elmish.GameConfig"/> to raylib window flags. Must be
  /// called before <c>InitWindow</c>.
  /// </summary>
  static member ApplyConfig: config: GameConfig -> unit
  interface IWindow
