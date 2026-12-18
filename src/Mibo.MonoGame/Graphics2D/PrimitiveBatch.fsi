namespace Mibo.Elmish.Graphics2D

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities

/// <summary>
/// A primitive group tracked for flushing.
/// </summary>
[<Struct>]
type private PrimitiveGroup = {
  PrimitiveType: PrimitiveType
  StartVertex: int
  VertexCount: int
}

/// <summary>
/// Batch renderer for 2D primitive shapes using vertex arrays and
/// <c>GraphicsDevice.DrawUserPrimitives</c>.
/// </summary>
/// <remarks>
/// <para>
/// Mirrors raylib's primitive rendering (circles, rings, triangles, lines,
/// polygons, etc.) on top of MonoGame. The batch accumulates vertices in
/// managed arrays and flushes them as <c>PrimitiveType</c> groups. This avoids
/// per-geometry GPU resource allocation; <c>DrawUserPrimitives</c> copies the
/// current vertex span to the device on flush.
/// </para>
/// <para>
/// The renderer owns one <c>PrimitiveBatch</c> alongside its <c>SpriteBatch</c>.
/// State transitions (camera changes, <c>DrawImmediate</c>) flush both batches
/// before re-entering with updated transform settings.
/// </para>
/// </remarks>
type PrimitiveBatch =
  new: graphicsDevice: GraphicsDevice -> PrimitiveBatch
  /// <summary>Gets or sets the default thick-line width used by SetLineWidth.</summary>
  member LineWidth: float32 with get, set
  /// <summary>Begins a batch with the given world/camera transform.</summary>
  member Begin: matrix: Matrix -> unit
  /// <summary>Ends the batch, flushing any remaining vertices.</summary>
  member End: unit -> unit
  /// <summary>Changes the active world/camera transform mid-batch.</summary>
  /// <remarks>Flushes pending vertices, updates the transform, then resumes.</remarks>
  member SetTransform: matrix: Matrix -> unit
  /// <summary>Replaces the effect used during flush.</summary>
  /// <remarks>ValueNone restores the internal BasicEffect.</remarks>
  member SetEffect: effect: Effect voption -> unit
  /// <summary>Changes the blend state applied during flush.</summary>
  member SetBlendState: blend: BlendState -> unit
  /// <summary>Changes the rasterizer state applied during flush.</summary>
  member SetRasterizerState: rasterizer: RasterizerState -> unit
  /// <summary>Flushes all buffered primitive groups to the GPU.</summary>
  member Flush: unit -> unit
  /// <summary>Adds a single line segment with the given color.</summary>
  /// <remarks>On the DX12 backend the segment is emitted as a 1px quad —
  /// see <c>linesAsTriangles</c>.</remarks>
  member AddLine: start: Vector2 * ``end``: Vector2 * color: Color -> unit
  /// <summary>Adds a line strip with the given color.</summary>
  /// <remarks>
  /// On the DX12 backend the strip is emitted as a mitered 1px ribbon (triangle
  /// strip) so joints stay closed — see <c>linesAsTriangles</c>. Closed strips
  /// (first point equal to the last) miter across the wrap joint.
  /// </remarks>
  member AddLineStrip: points: Vector2 array * color: Color -> unit
  /// <summary>Adds a triangle list with the given vertices.</summary>
  member AddTriangles: verts: VertexPositionColor array -> unit

  /// <summary>Adds a triangle fan by decomposing into a triangle list.</summary>
  /// <param name="points">
  /// <c>points[0]</c> is the fan center; <c>points[1..]</c> are the rim vertices
  /// in order. <c>points.Length</c> must be at least 3.
  /// </param>
  /// <param name="color">Vertex color applied to every generated vertex.</param>
  /// <param name="closeLoop">
  /// When <c>true</c> (default), the last rim vertex is connected back to
  /// <c>points[1]</c>, closing the fan into a loop. Use <c>false</c> for open
  /// arcs (e.g. a partial circle sector) where connecting the ends would draw
  /// an unwanted chord across the mouth.
  /// </param>
  member AddTriangleFan:
    points: Vector2 array * color: Color * ?closeLoop: bool -> unit

  /// <summary>Adds a triangle strip with the given color.</summary>
  member AddTriangleStrip: points: Vector2 array * color: Color -> unit

  /// <summary>
  /// Adds a thick line as a quad (two triangles) with the given thickness and color.
  /// </summary>
  member AddLineThick:
    start: Vector2 * ``end``: Vector2 * thickness: float32 * color: Color ->
      unit

  interface IDisposable
