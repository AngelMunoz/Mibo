namespace Mibo.Elmish

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Windowing

/// <summary>
/// The MonoGame <see cref="T:Mibo.Windowing.IWindow"/>: drives the host's
/// GraphicsDeviceManager. Registered by the runtime hosts.
/// </summary>
/// <param name="graphics">The host's GraphicsDeviceManager.</param>
/// <param name="minWidth">Minimum client width in pixels; 0 means no minimum.</param>
/// <param name="minHeight">Minimum client height in pixels; 0 means no minimum.</param>
type MonoGameWindow =
  new:
    graphics: GraphicsDeviceManager * minWidth: int * minHeight: int ->
      MonoGameWindow

  /// <summary>
  /// Translates the window-management fields of a
  /// <see cref="T:Mibo.Elmish.GameConfig"/> to window and device settings.
  /// Runs before the DeviceConfig callbacks, which can still override.
  /// </summary>
  static member ApplyConfig:
    config: GameConfig * game: Game * graphics: GraphicsDeviceManager -> unit

  /// <summary>
  /// Per-frame window bookkeeping: outside exclusive fullscreen, resizes the
  /// backbuffer when the client area changes (clamped to the minimum size),
  /// then tracks the backbuffer size in the context dimensions.
  /// </summary>
  /// <remarks>
  /// The context tracks the BACKBUFFER, not the client area: in exclusive
  /// fullscreen the two differ, and the backbuffer is what the pipelines draw
  /// to. Exclusive fullscreen owns its backbuffer size, so the resize step is
  /// skipped there. No-op while minimized (a zero client area is not a valid
  /// backbuffer).
  /// </remarks>
  member SyncBackBuffer: game: Game * ctx: GameContext -> unit
  interface IWindow
