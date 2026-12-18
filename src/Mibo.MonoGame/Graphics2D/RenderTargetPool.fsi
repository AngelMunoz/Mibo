namespace Mibo.Elmish.Graphics2D

open System.Collections.Generic
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish

/// <summary>
/// Provides pooled render targets to avoid per-frame allocation and disposal
/// of <see cref="T:Microsoft.Xna.Framework.Graphics.RenderTarget2D"/> resources.
/// </summary>
/// <remarks>
/// Acquired targets remain in use until <see cref="M:Mibo.Elmish.Graphics2D.IRenderTargetPool.ReleaseAll"/>
/// is called, typically once per frame. Targets are keyed by dimensions and reused
/// across frames without being disposed, avoiding GPU allocation overhead.
/// </remarks>
type IRenderTargetPool =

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
/// Default implementation of <see cref="T:Mibo.Elmish.Graphics2D.IRenderTargetPool"/>
/// using a dictionary keyed by (width, height) dimensions.
/// Stores targets in per-dimension queues for FIFO reuse.
/// </summary>
/// <remarks>
/// Dispose the pool when the application shuts down to dispose all pooled targets.
/// Idle targets kept per dimension are capped by <paramref name="maxIdlePerDimension"/>
/// so that repeated window resizes (which produce many distinct dimensions) don't
/// retain GPU memory for sizes that may never be requested again. Excess idle
/// targets are disposed at <see cref="M:Mibo.Elmish.Graphics2D.IRenderTargetPool.ReleaseAll"/> time.
/// </remarks>
type RenderTargetPool =
  new: gd: GraphicsDevice * ?maxIdlePerDimension: int -> RenderTargetPool
  interface IRenderTargetPool
  interface System.IDisposable
