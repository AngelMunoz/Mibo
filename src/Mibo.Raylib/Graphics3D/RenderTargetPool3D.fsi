namespace Mibo.Elmish.Graphics3D

#nowarn "9"

open System.Collections.Generic
open Microsoft.FSharp.NativeInterop
open Raylib_cs
open Mibo.Elmish

/// <summary>
/// Provides pooled render textures to avoid per-frame allocation and disposal
/// of <see cref="T:Raylib_cs.RenderTexture2D"/> resources for 3D rendering.
/// </summary>
/// <remarks>
/// Acquired textures remain in use until <see cref="M:Mibo.Elmish.Graphics3D.IRenderTargetPool3D.ReleaseAll"/>
/// is called, typically once per frame. Textures are keyed by dimensions and reused
/// across frames without being destroyed, avoiding GPU allocation overhead.
/// </remarks>
type IRenderTargetPool3D =

  /// <summary>
  /// Acquires a render texture matching the given dimensions.
  /// Reuses a previously released texture if available, otherwise creates a new one.
  /// The depth attachment is a renderbuffer (not sampleable).
  /// </summary>
  /// <returns>A render texture with the specified width and height.</returns>
  abstract Acquire: width: int * height: int -> RenderTexture2D

  /// <summary>
  /// Acquires a render texture whose depth attachment is a sampleable <b>texture</b> (not a
  /// renderbuffer). Use this for scene RTs when post-process effects need to sample depth
  /// (fog, depth-of-field, SSAO). Reuses a previously released texture if available, otherwise
  /// creates a new custom FBO (color texture + depth texture). More expensive to create than
  /// <see cref="M:Mibo.Elmish.Graphics3D.IRenderTargetPool3D.Acquire"/>, so only request it when depth
  /// sampling is actually needed.
  /// </summary>
  /// <returns>A render texture with a sampleable depth attachment.</returns>
  abstract AcquireWithDepth: width: int * height: int -> RenderTexture2D

  /// <summary>
  /// Returns all currently held textures to the pool. Call once per frame
  /// after rendering is complete. Textures are retained for future reuse.
  /// </summary>
  abstract ReleaseAll: unit -> unit

/// <summary>
/// Default implementation of <see cref="T:Mibo.Elmish.Graphics3D.IRenderTargetPool3D"/>
/// using a dictionary keyed by (width, height) dimensions.
/// Stores textures in per-dimension queues for FIFO reuse.
/// </summary>
/// <remarks>
/// Dispose the pool when the application shuts down to unload all pooled textures.
/// </remarks>
type RenderTargetPool3D =
  new: unit -> RenderTargetPool3D
  interface IRenderTargetPool3D
  interface System.IDisposable
