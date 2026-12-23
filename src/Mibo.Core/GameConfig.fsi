namespace Mibo.Elmish

open Mibo.Windowing

/// <summary>
/// Configuration for game window and framerate settings.
/// </summary>
/// <remarks>
/// Config callbacks return a new GameConfig with desired changes applied.
/// Use <see cref="M:Mibo.Elmish.Program.withConfig"/> to register callbacks.
/// </remarks>
[<Struct>]
type GameConfig = {
  /// Window width in pixels. Default: 800.
  Width: int
  /// Window height in pixels. Default: 600.
  Height: int
  /// Window title.
  Title: string
  /// Target render rate. <c>ValueNone</c> = use the backend's default (60 FPS
  /// on MonoGame and Raylib); <c>ValueSome n</c> = apply n (MonoGame fixed
  /// timestep at 1/n, Raylib <c>SetTargetFPS n</c>, where <c>0</c> is uncapped
  /// on Raylib). Defaults to <c>ValueNone</c>.
  TargetFPS: int voption
  /// Minimum window width in pixels. When set, enables resizable window.
  MinWidth: int voption
  /// Minimum window height in pixels. When set, enables resizable window.
  MinHeight: int voption
  /// Whether the user can resize the window. Default: false. Setting
  /// <c>MinWidth</c> or <c>MinHeight</c> also enables it.
  Resizable: bool
  /// Window presentation mode at startup. Default: <c>Windowed</c>.
  WindowMode: WindowMode
  /// Start with a hidden window when the backend supports it. Default: false.
  Hidden: bool
}

module GameConfig =
  val defaultConfig: GameConfig
  val withWidth: width: int -> config: GameConfig -> GameConfig
  val withHeight: height: int -> config: GameConfig -> GameConfig
  val withMinWidth: width: int -> config: GameConfig -> GameConfig
  val withMinHeight: height: int -> config: GameConfig -> GameConfig
  val withTitle: title: string -> config: GameConfig -> GameConfig
  /// Set the target render rate (MonoGame fixed timestep at 1/fps, Raylib
  /// <c>SetTargetFPS</c>). Omit it (the default) to use the backend's default
  /// (60 FPS on MonoGame and Raylib). Pass <c>0</c> on Raylib for uncapped FPS.
  val withTargetFPS: fps: int -> config: GameConfig -> GameConfig
  /// Allow the user to resize the window.
  val withResizable: config: GameConfig -> GameConfig
  /// Set the window presentation mode at startup (windowed, borderless
  /// fullscreen, or exclusive fullscreen).
  val withWindowMode: mode: WindowMode -> config: GameConfig -> GameConfig
  /// Start with a hidden window when the backend supports it.
  val withHidden: config: GameConfig -> GameConfig
