namespace Mibo.Elmish.Graphics3D

open System.Collections.Generic
open Microsoft.Xna.Framework.Graphics

/// <summary>
/// Provides pooled render targets to avoid per-frame allocation and disposal
/// of <see cref="T:Microsoft.Xna.Framework.Graphics.RenderTarget2D"/> resources for 3D rendering.
/// </summary>
/// <remarks>
/// Acquired targets remain in use until <see cref="M:Mibo.Elmish.Graphics3D.IRenderTargetPool3D.ReleaseAll"/>
/// is called, typically once per frame. Targets are keyed by dimensions and reused
/// across frames without being disposed, avoiding GPU allocation overhead.
/// </remarks>
type IRenderTargetPool3D =

  /// <summary>
  /// Acquires a render target matching the given dimensions.
  /// Reuses a previously released target if available, otherwise creates a new one.
  /// </summary>
  /// <returns>A render target with the specified width and height.</returns>
  abstract Acquire: width: int * height: int -> RenderTarget2D

  /// <summary>
  /// Returns all currently held targets to the pool. Call once per frame
  /// after rendering is complete. Targets are retained for future reuse.
  /// </summary>
  abstract ReleaseAll: unit -> unit

/// <summary>
/// Default implementation of <see cref="T:Mibo.Elmish.Graphics3D.IRenderTargetPool3D"/>.
/// Uses a dictionary keyed by (width, height) dimensions.
/// </summary>
/// <remarks>
/// Dispose the pool when the application shuts down to dispose all pooled targets.
/// Idle targets kept per dimension are capped by <paramref name="maxIdlePerDimension"/>
/// so that repeated window resizes don't retain GPU memory for transient dimensions.
/// </remarks>
type RenderTargetPool3D =
  new: gd: GraphicsDevice * ?maxIdlePerDimension: int -> RenderTargetPool3D
  interface IRenderTargetPool3D
  interface System.IDisposable
