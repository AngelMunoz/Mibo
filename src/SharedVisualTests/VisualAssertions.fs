namespace Mibo.VisualTests

open System
open System.IO
open System.Text
open Expecto

/// <summary>
/// Pixel assertions over immutable <see cref="T:Mibo.VisualTests.CapturedFrame"/>
/// byte arrays. Everything here runs on the calling Expecto worker thread —
/// no GPU context is touched, so parallel tests never interfere.
/// </summary>
module VisualAssert =

  /// <summary>Artifact directory name for the raylib backend.</summary>
  let backendRaylib = "raylib"

  /// <summary>Artifact directory name for the MonoGame backend.</summary>
  let backendMonoGame = "monogame"

  /// <summary>Reads one pixel (<c>y = 0</c> is the top row).</summary>
  let pixelAt (frame: CapturedFrame) (x: int) (y: int) : RgbaColor =
    if x < 0 || y < 0 || x >= frame.Width || y >= frame.Height then
      invalidArg
        "x"
        $"Pixel (%d{x},%d{y}) is outside the %d{frame.Width}x%d{frame.Height} frame."

    let i = (y * frame.Width + x) * 4

    {
      R = frame.Rgba[i]
      G = frame.Rgba[i + 1]
      B = frame.Rgba[i + 2]
      A = frame.Rgba[i + 3]
    }

  /// <summary>
  /// Averages the pixels in <paramref name="region"/> (clamped to the frame).
  /// </summary>
  let regionAverage (frame: CapturedFrame) (region: PixelRegion) : RgbaColor =
    let x0 = max 0 region.X
    let y0 = max 0 region.Y
    let x1 = min frame.Width (region.X + region.W)
    let y1 = min frame.Height (region.Y + region.H)

    if x1 <= x0 || y1 <= y0 then
      invalidArg "region" "Region is empty after clamping it to the frame."

    let mutable r = 0L
    let mutable g = 0L
    let mutable b = 0L
    let mutable a = 0L

    for y = y0 to y1 - 1 do
      for x = x0 to x1 - 1 do
        let i = (y * frame.Width + x) * 4
        r <- r + int64 frame.Rgba[i]
        g <- g + int64 frame.Rgba[i + 1]
        b <- b + int64 frame.Rgba[i + 2]
        a <- a + int64 frame.Rgba[i + 3]

    let n = int64((x1 - x0) * (y1 - y0))

    {
      R = byte(r / n)
      G = byte(g / n)
      B = byte(b / n)
      A = byte(a / n)
    }

  /// <summary>Absolute per-channel distance between two bytes.</summary>
  let inline channelDistance (a: byte) (b: byte) : int = abs(int a - int b)

  /// <summary>
  /// True when every channel of <paramref name="a"/> is within
  /// <paramref name="tolerance"/> of <paramref name="b"/>.
  /// </summary>
  let colorsMatch (tolerance: int) (a: RgbaColor) (b: RgbaColor) : bool =
    channelDistance a.R b.R <= tolerance
    && channelDistance a.G b.G <= tolerance
    && channelDistance a.B b.B <= tolerance
    && channelDistance a.A b.A <= tolerance

  /// <summary>
  /// Fraction of pixels in <paramref name="region"/> (clamped to the frame)
  /// that match <paramref name="expected"/> within <paramref name="tolerance"/>.
  /// </summary>
  let matchRatio
    (frame: CapturedFrame)
    (region: PixelRegion)
    (expected: RgbaColor)
    (tolerance: int)
    : float =
    let x0 = max 0 region.X
    let y0 = max 0 region.Y
    let x1 = min frame.Width (region.X + region.W)
    let y1 = min frame.Height (region.Y + region.H)

    if x1 <= x0 || y1 <= y0 then
      invalidArg "region" "Region is empty after clamping it to the frame."

    let mutable matches = 0
    let mutable total = 0

    for y = y0 to y1 - 1 do
      for x = x0 to x1 - 1 do
        total <- total + 1

        if colorsMatch tolerance (pixelAt frame x y) expected then
          matches <- matches + 1

    float matches / float total

  /// <summary>
  /// True when at least one pixel in <paramref name="region"/> differs from
  /// <paramref name="clearColor"/> beyond <paramref name="tolerance"/> —
  /// proves something was drawn there.
  /// </summary>
  let isRegionNonClear
    (frame: CapturedFrame)
    (region: PixelRegion)
    (clearColor: RgbaColor)
    (tolerance: int)
    : bool =
    matchRatio frame region clearColor tolerance < 1.0

  /// <summary>
  /// Compares two same-size frames pixel by pixel. A pixel mismatches when any
  /// channel differs by more than <paramref name="channelTolerance"/>.
  /// Passes when the mismatch ratio is within
  /// <paramref name="maxMismatchRatio"/>.
  /// </summary>
  let diffFrames
    (actual: CapturedFrame)
    (expected: CapturedFrame)
    (channelTolerance: int)
    (maxMismatchRatio: float)
    : FrameDiffResult =
    if actual.Width <> expected.Width || actual.Height <> expected.Height then
      invalidArg
        "expected"
        $"Size mismatch: actual is %d{actual.Width}x%d{actual.Height} but expected is %d{expected.Width}x%d{expected.Height}."

    let total = actual.Width * actual.Height
    let mutable mismatches = 0

    for i = 0 to total - 1 do
      let o = i * 4

      let same =
        channelDistance actual.Rgba[o] expected.Rgba[o] <= channelTolerance
        && channelDistance actual.Rgba[o + 1] expected.Rgba[o + 1]
           <= channelTolerance
        && channelDistance actual.Rgba[o + 2] expected.Rgba[o + 2]
           <= channelTolerance
        && channelDistance actual.Rgba[o + 3] expected.Rgba[o + 3]
           <= channelTolerance

      if not same then
        mismatches <- mismatches + 1

    let ratio = if total = 0 then 0.0 else float mismatches / float total

    {
      MismatchCount = mismatches
      TotalPixels = total
      MismatchRatio = ratio
      Passed = ratio <= maxMismatchRatio
    }

  /// <summary>
  /// Builds a diff image: matched pixels are black, mismatched pixels are
  /// bright red. Same size and layout as the compared frames.
  /// </summary>
  let diffImage
    (actual: CapturedFrame)
    (expected: CapturedFrame)
    (channelTolerance: int)
    : byte[] =
    if actual.Width <> expected.Width || actual.Height <> expected.Height then
      invalidArg "expected" "Size mismatch: frames must have the same size."

    let total = actual.Width * actual.Height
    let bytes = Array.zeroCreate<byte>(total * 4)

    for i = 0 to total - 1 do
      let o = i * 4

      let same =
        channelDistance actual.Rgba[o] expected.Rgba[o] <= channelTolerance
        && channelDistance actual.Rgba[o + 1] expected.Rgba[o + 1]
           <= channelTolerance
        && channelDistance actual.Rgba[o + 2] expected.Rgba[o + 2]
           <= channelTolerance
        && channelDistance actual.Rgba[o + 3] expected.Rgba[o + 3]
           <= channelTolerance

      if same then
        bytes[o] <- 0uy
        bytes[o + 1] <- 0uy
        bytes[o + 2] <- 0uy
        bytes[o + 3] <- 255uy
      else
        bytes[o] <- 255uy
        bytes[o + 1] <- 0uy
        bytes[o + 2] <- 0uy
        bytes[o + 3] <- 255uy

    bytes

  /// <summary>Builds a frame filled with one solid color.</summary>
  let solidFrame (width: int) (height: int) (color: RgbaColor) : CapturedFrame =
    let bytes = Array.zeroCreate<byte>(width * height * 4)

    for i = 0 to width * height - 1 do
      bytes[i * 4] <- color.R
      bytes[i * 4 + 1] <- color.G
      bytes[i * 4 + 2] <- color.B
      bytes[i * 4 + 3] <- color.A

    {
      Width = width
      Height = height
      Rgba = bytes
    }

  /// <summary>Paints a solid rectangle into a frame (clamped to the frame).</summary>
  let fillRect
    (frame: CapturedFrame)
    (region: PixelRegion)
    (color: RgbaColor)
    : unit =
    let x0 = max 0 region.X
    let y0 = max 0 region.Y
    let x1 = min frame.Width (region.X + region.W)
    let y1 = min frame.Height (region.Y + region.H)

    for y = y0 to y1 - 1 do
      for x = x0 to x1 - 1 do
        let i = (y * frame.Width + x) * 4
        frame.Rgba[i] <- color.R
        frame.Rgba[i + 1] <- color.G
        frame.Rgba[i + 2] <- color.B
        frame.Rgba[i + 3] <- color.A

  /// <summary>
  /// Makes a test name safe for a directory: keeps letters, digits, dash, and
  /// underscore; maps every other char (and runs of them) to one dash.
  /// </summary>
  let sanitizeName(name: string) : string =
    let builder = StringBuilder(name.Length)
    let mutable lastWasDash = true

    for c in name do
      if
        (c >= 'a' && c <= 'z')
        || (c >= 'A' && c <= 'Z')
        || (c >= '0' && c <= '9')
        || c = '_'
      then
        builder.Append(c) |> ignore
        lastWasDash <- false
      elif not lastWasDash then
        builder.Append('-') |> ignore
        lastWasDash <- true

    let result = builder.ToString().Trim('-')

    if result.Length = 0 then "test" else result

  /// <summary>
  /// Finds the repo root by walking up from the test binary to
  /// <c>Mibo.slnx</c>. Falls back to the binary directory.
  /// </summary>
  let repoRoot() : string =
    let rec walk (dir: string) (depth: int) : string =
      if depth > 10 || String.IsNullOrEmpty dir then
        AppContext.BaseDirectory
      elif File.Exists(Path.Combine(dir, "Mibo.slnx")) then
        dir
      else
        let parent = Path.GetDirectoryName(dir)

        if String.IsNullOrEmpty parent || parent = dir then
          AppContext.BaseDirectory
        else
          walk parent (depth + 1)

    walk AppContext.BaseDirectory 0

  /// <summary>
  /// Per-backend artifact root:
  /// <c>&lt;repo&gt;/artifacts/visual-tests/&lt;backend&gt;/</c>.
  /// </summary>
  let backendDir(backend: string) : string =
    Path.Combine(repoRoot(), "artifacts", "visual-tests", backend)

  /// <summary>
  /// Per-test artifact directory (never shared across backends or tests):
  /// <c>&lt;repo&gt;/artifacts/visual-tests/&lt;backend&gt;/&lt;test&gt;/</c>.
  /// </summary>
  let artifactsDir (backend: string) (testName: string) : string =
    Path.Combine(backendDir backend, sanitizeName testName)

  /// <summary>Writes a frame to <paramref name="path"/> as a PNG file.</summary>
  let writeFramePng (path: string) (frame: CapturedFrame) : unit =
    PngCodec.writeRgbaPng path frame.Width frame.Height frame.Rgba

  /// <summary>
  /// Writes failure artifacts (<c>actual.png</c> plus <c>expected.png</c> and
  /// <c>diff.png</c> when an expected frame is given) into the per-test
  /// directory. Returns the directory path.
  /// </summary>
  let writeFailureArtifacts
    (backend: string)
    (testName: string)
    (actual: CapturedFrame)
    (expected: CapturedFrame voption)
    : string =
    let dir = artifactsDir backend testName
    writeFramePng (Path.Combine(dir, "actual.png")) actual

    match expected with
    | ValueSome want ->
      writeFramePng (Path.Combine(dir, "expected.png")) want

      let diff = {
        Width = actual.Width
        Height = actual.Height
        Rgba = diffImage actual want 2
      }

      writeFramePng (Path.Combine(dir, "diff.png")) diff
    | ValueNone -> ()

    dir

  /// <summary>
  /// Always saves <c>actual.png</c> into the per-test artifact directory
  /// (gitignored under <c>artifacts/visual-tests/</c>) so every run can be
  /// inspected visually, then runs <paramref name="check"/>. On failure, also
  /// writes <c>expected.png</c> and <c>diff.png</c> when an expected frame is
  /// given and re-raises with the artifact directory in the message.
  /// </summary>
  let withFailureArtifacts
    (backend: string)
    (testName: string)
    (actual: CapturedFrame)
    (expected: CapturedFrame voption)
    (check: unit -> unit)
    : unit =
    let dir = artifactsDir backend testName
    writeFramePng (Path.Combine(dir, "actual.png")) actual

    try
      check()
    with ex ->
      let failDir = writeFailureArtifacts backend testName actual expected

      raise(
        Exception($"Visual assertion failed; see artifacts in %s{failDir}.", ex)
      )

  /// <summary>Asserts one pixel matches within a per-channel tolerance.</summary>
  let expectPixelNear
    (frame: CapturedFrame)
    (x: int)
    (y: int)
    (expected: RgbaColor)
    (tolerance: int)
    (message: string)
    : unit =
    let actual = pixelAt frame x y

    Expect.isTrue
      (colorsMatch tolerance actual expected)
      $"%s{message} at (%d{x},%d{y}): expected %A{expected} but got %A{actual} (tolerance %d{tolerance})."

  /// <summary>
  /// Asserts two frames match within a channel tolerance and mismatch ratio.
  /// </summary>
  let expectFramesSimilar
    (actual: CapturedFrame)
    (expected: CapturedFrame)
    (channelTolerance: int)
    (maxMismatchRatio: float)
    (message: string)
    : unit =
    let diff = diffFrames actual expected channelTolerance maxMismatchRatio

    Expect.isTrue
      diff.Passed
      $"%s{message}: mismatch ratio %f{diff.MismatchRatio} (%d{diff.MismatchCount}/%d{diff.TotalPixels}) is over %f{maxMismatchRatio} (channel tolerance %d{channelTolerance})."

  /// <summary>
  /// Asserts a steady-state allocation measurement: the measured frame count
  /// matches and no counter went negative. Prints the numbers to the test log.
  /// </summary>
  let expectAllocations
    (measurement: AllocMeasurement)
    (expectedFrames: int)
    : unit =
    Expect.equal
      measurement.MeasuredFrames
      expectedFrames
      "Measured frame count"

    Expect.isTrue
      (measurement.TotalBytes >= 0L)
      $"TotalBytes must be >= 0 but got %d{measurement.TotalBytes}."

    Expect.isTrue
      (measurement.BytesPerFrame >= 0L)
      $"BytesPerFrame must be >= 0 but got %d{measurement.BytesPerFrame}."

    printfn
      "steady-state allocations: warmup=%d measured=%d total=%dB bytesPerFrame=%dB"
      measurement.WarmupFrames
      measurement.MeasuredFrames
      measurement.TotalBytes
      measurement.BytesPerFrame
