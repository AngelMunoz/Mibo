namespace Mibo.VisualTests

open System
open System.IO
open System.IO.Compression
open System.Text

/// <summary>
/// Minimal pure-managed PNG writer (RGBA, 8-bit, non-interlaced) built on
/// <c>ZLibStream</c> plus CRC32. Zero native/GPU dependency, so diff/actual
/// PNGs can be written safely from parallel CPU threads without touching the
/// GPU context.
/// </summary>
module PngCodec =

  /// <summary>The 8-byte PNG file signature.</summary>
  let magicHeader: byte[] = [|
    0x89uy
    0x50uy
    0x4Euy
    0x47uy
    0x0Duy
    0x0Auy
    0x1Auy
    0x0Auy
  |]

  let private crcTable: uint32[] =
    Array.init 256 (fun n ->
      let mutable c = uint32 n

      for _ = 1 to 8 do
        c <- if c &&& 1u = 1u then 0xEDB88320u ^^^ (c >>> 1) else c >>> 1

      c)

  let private crc32 (data: byte[]) (offset: int) (count: int) : uint32 =
    let mutable crc = 0xFFFFFFFFu

    for i = offset to offset + count - 1 do
      let index = int((crc ^^^ uint32 data[i]) &&& 0xFFu)
      crc <- crcTable[index] ^^^ (crc >>> 8)

    crc ^^^ 0xFFFFFFFFu

  let private writeUInt32BE (writer: BinaryWriter) (value: uint32) : unit =
    writer.Write(byte(value >>> 24))
    writer.Write(byte((value >>> 16) &&& 0xFFu))
    writer.Write(byte((value >>> 8) &&& 0xFFu))
    writer.Write(byte(value &&& 0xFFu))

  let private writeChunk
    (writer: BinaryWriter)
    (chunkType: string)
    (data: byte[])
    : unit =
    let typeBytes = Encoding.ASCII.GetBytes(chunkType)
    writeUInt32BE writer (uint32 data.Length)
    writer.Write(typeBytes)
    writer.Write(data)
    let crcData = Array.append typeBytes data
    writeUInt32BE writer (crc32 crcData 0 crcData.Length)

  /// <summary>
  /// Writes top-down RGBA bytes to <paramref name="path"/> as a PNG file.
  /// Creates a missing directory. Overwrites an existing file.
  /// </summary>
  /// <param name="path">The file path.</param>
  /// <param name="width">Image width in pixels.</param>
  /// <param name="height">Image height in pixels.</param>
  /// <param name="rgba">
  /// Pixel bytes in RGBA order, <c>width * height * 4</c> long, top-down.
  /// </param>
  let writeRgbaPng
    (path: string)
    (width: int)
    (height: int)
    (rgba: byte[])
    : unit =
    let expected = width * height * 4

    if rgba.Length <> expected then
      invalidArg
        "rgba"
        $"Expected %d{expected} bytes for a %d{width}x%d{height} frame but got %d{rgba.Length}."

    let dir = Path.GetDirectoryName(path)

    if not(String.IsNullOrEmpty dir) then
      Directory.CreateDirectory(dir) |> ignore

    // Raw scanlines: one filter byte (0 = none) plus the RGBA row.
    let stride = width * 4
    let raw = Array.zeroCreate<byte>(height * (stride + 1))

    for y = 0 to height - 1 do
      raw[y * (stride + 1)] <- 0uy
      Array.Copy(rgba, y * stride, raw, y * (stride + 1) + 1, stride)

    use stream = File.Create(path)
    use writer = new BinaryWriter(stream)
    writer.Write(magicHeader)

    use ihdrStream = new MemoryStream()
    use ihdrWriter = new BinaryWriter(ihdrStream)
    writeUInt32BE ihdrWriter (uint32 width)
    writeUInt32BE ihdrWriter (uint32 height)
    ihdrWriter.Write(8uy) // Bit depth.
    ihdrWriter.Write(6uy) // Color type: truecolor with alpha.
    ihdrWriter.Write(0uy) // Compression method.
    ihdrWriter.Write(0uy) // Filter method.
    ihdrWriter.Write(0uy) // Interlace method: none.
    writeChunk writer "IHDR" (ihdrStream.ToArray())

    use compressed = new MemoryStream()

    do
      use compressor =
        new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen = true)

      compressor.Write(raw, 0, raw.Length)

    writeChunk writer "IDAT" (compressed.ToArray())
    writeChunk writer "IEND" [||]
