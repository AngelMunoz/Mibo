namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =
  /// <summary>
  /// Returns true when the active backend needs the offscreen render-target
  /// path for screenshots.
  /// </summary>
  val internal useRenderTargetScreenshots: unit -> bool

  /// <summary>The render target that the active screenshot owns, if any.</summary>
  val internal currentOffscreenTarget: unit -> RenderTarget2D voption

  /// <summary>
  /// An offscreen target and full-screen blit for MonoGame Vulkan screenshots.
  /// </summary>
  type internal OffscreenScreenshot =
    inherit IDisposable

    /// <summary>Binds the offscreen target for scene rendering.</summary>
    abstract BeginDraw: unit -> Result<unit, ScreenshotError>

    /// <summary>Binds the back buffer and blits the offscreen target to it.</summary>
    abstract EndDrawAndBlit: unit -> unit

    /// <summary>Restores the previous render target without blitting.</summary>
    abstract RestoreTarget: unit -> unit

    /// <summary>Reads the offscreen target and encodes PNG bytes.</summary>
    abstract CapturePng: unit -> Result<ScreenshotPng, ScreenshotError>

  /// <summary>Creates an offscreen screenshot target for the device.</summary>
  module internal OffscreenScreenshot =
    val create: device: GraphicsDevice -> OffscreenScreenshot

  /// <summary>
  /// Saves the back buffer to a PNG file at the given path.
  /// </summary>
  /// <param name="device">The graphics device of the running game.</param>
  /// <param name="path">The file path. A missing directory is created.</param>
  /// <remarks>
  /// Call this at the end of draw, before the framework presents the frame.
  /// The readback and the PNG encoding run on the calling thread, so expect
  /// one slow frame per capture.
  /// </remarks>
  val captureScreenshot: device: GraphicsDevice -> path: string -> unit

  /// <summary>
  /// Encodes the back buffer to PNG bytes.
  /// </summary>
  /// <param name="device">The graphics device of the running game.</param>
  /// <returns>The PNG bytes, back-buffer width, and back-buffer height.</returns>
  /// <remarks>
  /// Call this at the end of draw, before the framework presents the frame.
  /// The readback and the PNG encoding run on the calling thread, so expect
  /// one slow frame per capture.
  /// </remarks>
  val captureScreenshotPng:
    device: GraphicsDevice -> Result<ScreenshotPng, ScreenshotError>
