namespace Mibo.Diagnostics

open System
open System.IO
open System.Runtime.InteropServices
open FSharp.NativeInterop
open Raylib_cs

/// <summary>Screen capture for the raylib backend.</summary>
module RaylibDiagnostics =

  let private withScreenImage(encode: Image -> int -> int -> 'T) : 'T =
    // Draw calls can still sit in the render batch at this point. Flush the
    // batch before reading the screen so the capture includes the whole frame.
    Rlgl.DrawRenderBatchActive()
    let width = Raylib.GetRenderWidth()
    let height = Raylib.GetRenderHeight()
    let pixels = Rlgl.ReadScreenPixels(width, height)

    try
      // rlgl hands back rows in top to bottom order with alpha forced to 255.
      let mutable image = Image()
      image.Data <- NativePtr.toVoidPtr pixels
      image.Width <- width
      image.Height <- height
      image.Mipmaps <- 1
      image.Format <- PixelFormat.UncompressedR8G8B8A8
      encode image width height
    finally
      Raylib.MemFree(NativePtr.toVoidPtr pixels)

  /// <summary>
  /// Saves the current frame buffer to a PNG file at the given path.
  /// </summary>
  /// <param name="path">The file path. A missing directory is created.</param>
  /// <remarks>
  /// Call this after the last draw call of the frame, so the frame is
  /// complete. The readback and the PNG encoding run on the calling thread,
  /// so expect one slow frame per capture.
  /// </remarks>
  let captureScreenshot(path: string) : unit =
    let dir = Path.GetDirectoryName(path)

    if not(String.IsNullOrEmpty dir) then
      Directory.CreateDirectory(dir) |> ignore

    withScreenImage(fun image _ _ ->
      // AnsiBuffer is a ref struct without IDisposable, so no `use` here.
      let pathBuffer = AnsiBuffer(path)

      try
        Raylib.ExportImage(image, pathBuffer.AsPointer()) |> ignore
      finally
        pathBuffer.Dispose())

  /// <summary>
  /// Encodes the current frame buffer to PNG bytes.
  /// </summary>
  /// <returns>The PNG bytes, render width, and render height.</returns>
  /// <remarks>
  /// Call this after the last draw call of the frame, so the frame is
  /// complete. The readback and the PNG encoding run on the calling thread,
  /// so expect one slow frame per capture.
  /// </remarks>
  let captureScreenshotPng() : struct (byte[] * int * int) =
    withScreenImage(fun image width height ->
      let extBuffer = AnsiBuffer(".png")
      let mutable fileSize = 0

      try
        use sizePtr = fixed &fileSize

        let pngPtr =
          Raylib.ExportImageToMemory(image, extBuffer.AsPointer(), sizePtr)

        if NativePtr.toNativeInt pngPtr = 0n || fileSize <= 0 then
          failwith "Raylib.ExportImageToMemory failed to encode PNG."

        try
          let bytes = Array.zeroCreate<byte> fileSize
          Marshal.Copy(NativePtr.toNativeInt pngPtr, bytes, 0, fileSize)
          struct (bytes, width, height)
        finally
          Raylib.MemFree(NativePtr.toVoidPtr pngPtr)
      finally
        extBuffer.Dispose())
