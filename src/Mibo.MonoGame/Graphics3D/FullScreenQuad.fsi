namespace Mibo.Elmish.Graphics3D

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>
/// A reusable fullscreen quad for post-process blits. Built against a graphics device on
/// first use; <see cref="M:Mibo.Elmish.Graphics3D.FullScreenQuad.Draw"/> applies an effect
/// over a two-triangle quad in clip space. The caller is responsible for binding the source
/// texture to a sampler and setting the active render target.
/// </summary>
type FullScreenQuad =
  new: gd: GraphicsDevice -> FullScreenQuad
  /// <summary>
  /// Draws the quad with <paramref name="effect"/> applied. The caller sets the render
  /// target and binds the source texture to the effect's sampler before calling.
  /// </summary>
  member Draw: effect: Effect -> unit
  interface System.IDisposable
