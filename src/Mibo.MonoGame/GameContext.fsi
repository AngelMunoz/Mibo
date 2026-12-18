namespace Mibo.Elmish

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Content
open Microsoft.Xna.Framework.Graphics

/// <summary>
/// Typed accessors for the MonoGame handles registered in a Core
/// <see cref="T:Mibo.Elmish.GameContext"/>.
/// </summary>
/// <remarks>
/// The MonoGame host registers <c>GraphicsDevice</c>, <c>ContentManager</c>, and
/// <c>Game</c> into the Core service registry (mirroring how the raylib backend
/// registers <c>IInput</c>/<c>IAssets</c>). These accessors retrieve them with
/// the same <c>getService</c>/<c>tryGetService</c> semantics as other services.
/// </remarks>
module MonoGameGameContext =
  /// <summary>
  /// Registers the host game's <c>GraphicsDevice</c>, <c>ContentManager</c>, and
  /// the <c>Game</c> itself into the <see cref="T:Mibo.Elmish.GameContext"/>.
  /// </summary>
  /// <remarks>
  /// Called once by <c>MiboGame</c> after the <c>GraphicsDevice</c> is created
  /// and before <see cref="M:Mibo.Elmish.ElmishLoop`2.Init"/>, so user
  /// <c>init</c> code can resolve every MonoGame handle.
  /// </remarks>
  val register: game: Game -> ctx: GameContext -> unit
  /// <summary>Gets the registered <c>GraphicsDevice</c>.</summary>
  /// <exception cref="T:System.Exception">Thrown if not registered (the host must call <c>register</c> first).</exception>
  val getGraphicsDevice: ctx: GameContext -> GraphicsDevice
  /// <summary>Gets the registered <c>ContentManager</c>.</summary>
  /// <exception cref="T:System.Exception">Thrown if not registered (the host must call <c>register</c> first).</exception>
  val getContentManager: ctx: GameContext -> ContentManager
  /// <summary>Gets the registered <c>Game</c> instance.</summary>
  /// <exception cref="T:System.Exception">Thrown if not registered (the host must call <c>register</c> first).</exception>
  val getGame: ctx: GameContext -> Game
  /// <summary>Returns the registered <c>GraphicsDevice</c>, or <c>ValueNone</c>.</summary>
  val tryGetGraphicsDevice: ctx: GameContext -> GraphicsDevice voption
  /// <summary>Returns the registered <c>ContentManager</c>, or <c>ValueNone</c>.</summary>
  val tryGetContentManager: ctx: GameContext -> ContentManager voption
  /// <summary>Returns the registered <c>Game</c> instance, or <c>ValueNone</c>.</summary>
  val tryGetGame: ctx: GameContext -> Game voption
