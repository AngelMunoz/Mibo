namespace Mibo.Adaptive

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Audio
open Mibo.Input
open Mibo.Elmish
open Mibo.Diagnostics
open Mibo.Windowing

/// <summary>
/// The MonoGame-backed adaptive host. Subclasses
/// <c>Microsoft.Xna.Framework.Game</c> and drives an
/// <see cref="T:Mibo.Adaptive.AdaptiveHeadless`1"/> runner from
/// <c>Update</c>/<c>Draw</c>.
/// </summary>
/// <remarks>
/// Construct one with an
/// <see cref="T:Mibo.Adaptive.AdaptiveMonoGameProgram`1"/> and call
/// <c>Run()</c>. The host owns the MonoGame window/graphics lifecycle and
/// delegates simulation to the adaptive runner — it holds no simulation state
/// of its own.
/// </remarks>
type AdaptiveMonoGameGame<'Frame> =
  new:
    mgProgram: AdaptiveMonoGameProgram<'Frame> -> AdaptiveMonoGameGame<'Frame>

  inherit Game
  override Initialize: unit -> unit
  override LoadContent: unit -> unit
  override Update: gameTime: Microsoft.Xna.Framework.GameTime -> unit
  override Draw: gameTime: Microsoft.Xna.Framework.GameTime -> unit
  override Dispose: disposing: bool -> unit
  interface IDisposable
