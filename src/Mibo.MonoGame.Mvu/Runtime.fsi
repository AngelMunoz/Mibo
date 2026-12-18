namespace Mibo.Elmish

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Audio
open Mibo.Diagnostics
open Mibo.Input
open Mibo.Windowing

/// <summary>
/// The MonoGame-backed game host. Subclasses <c>Microsoft.Xna.Framework.Game</c>
/// and drives a shared <see cref="T:Mibo.Elmish.ElmishLoop`2"/> from
/// <c>Update</c>/<c>Draw</c>.
/// </summary>
/// <remarks>
/// Construct one with a <see cref="T:Mibo.Elmish.Program`2"/> and call
/// <c>Run()</c>. The host owns the MonoGame window/graphics lifecycle and
/// delegates message processing to <c>ElmishLoop</c> — it holds no
/// dispatch/update state of its own.
/// </remarks>
type MiboGame<'Model, 'Msg> =
  new: mgProgram: MonoGameProgram<'Model, 'Msg> -> MiboGame<'Model, 'Msg>
  inherit Game
  override Initialize: unit -> unit
  override LoadContent: unit -> unit
  override Update: gameTime: GameTime -> unit
  override Draw: gameTime: GameTime -> unit
  override Dispose: disposing: bool -> unit
  interface IDisposable
