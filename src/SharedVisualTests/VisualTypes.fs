namespace Mibo.VisualTests

/// <summary>
/// RGBA byte color for captured frame pixels. Captures are always top-down
/// (<c>y = 0</c> is the top row) with RGBA byte order, on both backends.
/// </summary>
[<Struct>]
type RgbaColor = {
  /// <summary>Red channel (0-255).</summary>
  R: byte
  /// <summary>Green channel (0-255).</summary>
  G: byte
  /// <summary>Blue channel (0-255).</summary>
  B: byte
  /// <summary>Alpha channel (0-255).</summary>
  A: byte
}

/// <summary>Convenience constructors for <see cref="T:Mibo.VisualTests.RgbaColor"/>.</summary>
module RgbaColor =

  /// <summary>Creates a color from RGBA byte values.</summary>
  let inline create (r: byte) (g: byte) (b: byte) (a: byte) : RgbaColor = {
    R = r
    G = g
    B = b
    A = a
  }

  /// <summary>Creates an opaque color from RGB byte values (alpha = 255).</summary>
  let inline rgb (r: byte) (g: byte) (b: byte) : RgbaColor = create r g b 255uy

/// <summary>Pixel rectangle inside a captured frame (<c>y = 0</c> is the top row).</summary>
[<Struct>]
type PixelRegion = {
  /// <summary>Left edge in pixels.</summary>
  X: int
  /// <summary>Top edge in pixels.</summary>
  Y: int
  /// <summary>Width in pixels.</summary>
  W: int
  /// <summary>Height in pixels.</summary>
  H: int
}

/// <summary>Convenience constructors for <see cref="T:Mibo.VisualTests.PixelRegion"/>.</summary>
module PixelRegion =

  /// <summary>Creates a pixel region from left/top/width/height.</summary>
  let inline create (x: int) (y: int) (w: int) (h: int) : PixelRegion = {
    X = x
    Y = y
    W = w
    H = h
  }

/// <summary>
/// A captured frame: top-down (<c>y = 0</c> is the top row) RGBA bytes.
/// Immutable after capture — safe to assert over from parallel worker threads.
/// </summary>
[<Struct>]
type CapturedFrame = {
  /// <summary>Frame width in pixels.</summary>
  Width: int
  /// <summary>Frame height in pixels.</summary>
  Height: int
  /// <summary>
  /// Pixel bytes in RGBA order, <c>Width * Height * 4</c> long, top-down.
  /// </summary>
  Rgba: byte[]
}

/// <summary>Result of a tolerance-based frame comparison.</summary>
[<Struct>]
type FrameDiffResult = {
  /// <summary>Number of pixels whose channels differ beyond tolerance.</summary>
  MismatchCount: int
  /// <summary>Total compared pixels.</summary>
  TotalPixels: int
  /// <summary>MismatchCount / TotalPixels (0 when TotalPixels is 0).</summary>
  MismatchRatio: float
  /// <summary>True when MismatchRatio is within the allowed ratio.</summary>
  Passed: bool
}

/// <summary>Steady-state per-frame allocation measurement.</summary>
[<Struct>]
type AllocMeasurement = {
  /// <summary>Warmup frames run before measuring (excluded from totals).</summary>
  WarmupFrames: int
  /// <summary>Frames measured.</summary>
  MeasuredFrames: int
  /// <summary>Total bytes allocated across the measured frames.</summary>
  TotalBytes: int64
  /// <summary>TotalBytes / MeasuredFrames (0 when MeasuredFrames is 0).</summary>
  BytesPerFrame: int64
}

/// <summary>Convenience constructors for <see cref="T:Mibo.VisualTests.AllocMeasurement"/>.</summary>
module AllocMeasurement =

  /// <summary>Creates a measurement, deriving per-frame bytes from the total.</summary>
  let create
    (warmupFrames: int)
    (measuredFrames: int)
    (totalBytes: int64)
    : AllocMeasurement =
    {
      WarmupFrames = warmupFrames
      MeasuredFrames = measuredFrames
      TotalBytes = totalBytes
      BytesPerFrame =
        if measuredFrames > 0 then
          totalBytes / int64 measuredFrames
        else
          0L
    }
