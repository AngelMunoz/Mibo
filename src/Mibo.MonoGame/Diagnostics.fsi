namespace Mibo.Diagnostics

open System
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>Screen capture for the MonoGame backends.</summary>
module MonoGameDiagnostics =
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
