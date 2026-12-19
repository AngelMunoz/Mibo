namespace Mibo.Diagnostics

open System
open System.IO
open FSharp.NativeInterop
open Raylib_cs

/// <summary>Screen capture for the raylib backend.</summary>
module RaylibDiagnostics =
  /// <summary>
  /// Saves the current frame buffer to a PNG file at the given path.
  /// </summary>
  /// <param name="path">The file path. A missing directory is created.</param>
  /// <remarks>
  /// Call this after the last draw call of the frame, so the frame is
  /// complete. The readback and the PNG encoding run on the calling thread,
  /// so expect one slow frame per capture.
  /// </remarks>
  val captureScreenshot: path: string -> unit
  /// <summary>
  /// Encodes the current frame buffer to PNG bytes.
  /// </summary>
  /// <returns>The PNG bytes, render width, and render height.</returns>
  /// <remarks>
  /// Call this after the last draw call of the frame, so the frame is
  /// complete. The readback and the PNG encoding run on the calling thread,
  /// so expect one slow frame per capture.
  /// </remarks>
  val captureScreenshotPng: unit -> Result<ScreenshotPng, ScreenshotError>
