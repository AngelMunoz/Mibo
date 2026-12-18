namespace Mibo.Elmish.Graphics2D

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics2D.Lighting

/// <summary>Configuration for the <see cref="T:Mibo.Elmish.Graphics2D.Renderer2D`1"/></summary>
[<NoComparison>]
[<Struct>]
type Renderer2DConfig = {

  /// <summary>
  /// Background clear color applied before rendering commands.
  /// <see cref="F:Microsoft.FSharp.Core.ValueOption`1.ValueNone"/> skips clearing entirely,
  /// which is useful when composing multiple renderers (e.g., 2D overlay on 3D scene).
  /// <see cref="F:Microsoft.FSharp.Core.ValueOption`1.ValueSome"/> clears with the specified color.
  /// </summary>
  ClearColor: Color voption
}

/// <summary>Convenience values and functions for <see cref="T:Mibo.Elmish.Graphics2D.Renderer2DConfig"/></summary>
module Renderer2DConfig =
  /// <summary>
  /// Default configuration: black clear color. Post-processing is driven by
  /// <c>Command2D.PostProcess</c> emitted from the view, not configured here.
  /// </summary>
  val defaults: Renderer2DConfig
  /// <summary>
  /// Configuration that skips clearing the background.
  /// Use when this renderer composites on top of another renderer's output.
  /// </summary>
  val noClear: Renderer2DConfig

/// <summary>Indexed quad vertex layout produced by lit-sprite tessellation.</summary>
/// <remarks>
/// Vertices are ordered TL (top-left), TR (top-right), BR (bottom-right), BL (bottom-left).
/// The index pattern <c>[0;1;2; 0;2;3]</c> winds two triangles (TL,TR,BR) and (TL,BR,BL),
/// matching the legacy 6-vertex DrawUserPrimitives layout so visuals are identical.
/// Positions are world-space destination coordinates (the lit shader derives
/// <c>WorldPos = input.Position.xy</c>); the shared <c>MatrixTransform = view * projection</c>
/// is applied in the vertex shader.
/// </remarks>
[<NoComparison>]
[<Struct>]
type internal LitQuadVerts = {
  TL: VertexPositionColorTexture
  TR: VertexPositionColorTexture
  BR: VertexPositionColorTexture
  BL: VertexPositionColorTexture
}

/// <summary>Pure tessellation of a lit-sprite <see cref="SpriteState"/> into a 4-vertex quad.</summary>
/// <remarks>
/// Reproduces the corner-transform / UV / flip math from the original per-sprite draw path
/// verbatim. Negative <c>Source.Width</c>/<c>Height</c> signal a flip (same convention the
/// unlit SpriteBatch path turns into FlipHorizontally/FlipVertically); the flip is folded
/// into the UVs by swapping u0/u1 (v0/v1) so UVs stay in [0,1].
/// </remarks>
module internal LitBatchTessellation =
  /// <summary>
  /// Compute the UVs for the sprite's source rect, folding negative source
  /// width/height (flip) into u0/u1 (v0/v1) swaps. Returns (u0, u1, v0, v1)
  /// where (u0,v0) maps to the TL corner and (u1,v1) to the BR corner.
  /// </summary>
  val computeUvs:
    src: Rectangle ->
    texW: float32 ->
    texH: float32 ->
      struct (float32 * float32 * float32 * float32)

  /// <summary>
  /// Compute the four world-space destination corners with origin/rotation applied.
  /// Matches the legacy transformCorner helper exactly.
  /// </summary>
  val computeCorners:
    dest: Rectangle ->
    origin: Vector2 ->
    rotation: float32 ->
      struct (Vector2 * Vector2 * Vector2 * Vector2)

  /// <summary>Tessellate a lit sprite into a 4-vertex indexed quad.</summary>
  /// <param name="texW">The albedo texture's pixel width (for UV normalization).</param>
  /// <param name="texH">The albedo texture's pixel height.</param>
  /// <returns>The four quad vertices (TL, TR, BR, BL) in world space.</returns>
  val tessellate:
    sprite: SpriteState -> texW: float32 -> texH: float32 -> LitQuadVerts

  /// <summary>
  /// Index pattern for one tessellated quad: two triangles wound TL,TR,BR / TL,BR,BL.
  /// Add <c>baseVertex</c> to each to offset within a larger vertex buffer.
  /// </summary>
  val writeIndices: indices: int array -> offset: int -> baseVertex: int -> unit

  /// <summary>
  /// Pure batch-key change predicate. Returns true when the current sub-batch
  /// key (effect, texture, normalMap) differs from the incoming sprite's, so the
  /// accumulator must flush before appending. Exposed for unit testing the
  /// flush-trigger logic without a GraphicsDevice.
  /// </summary>
  /// <param name="hasBatch">Whether the accumulator currently has pending geometry.</param>
  /// <param name="curEffect">The effect reference of the current pending batch.</param>
  /// <param name="curTexture">The albedo texture reference of the current pending batch.</param>
  /// <param name="curNormalMap">The normal-map reference of the current pending batch.</param>
  /// <param name="effect">The incoming sprite's effect reference.</param>
  /// <param name="texture">The incoming sprite's albedo texture reference.</param>
  /// <param name="normalMap">The incoming sprite's normal-map reference.</param>
  val batchKeyChanged:
    hasBatch: bool ->
    curEffect: obj ->
    curTexture: obj ->
    curNormalMap: obj voption ->
    effect: obj ->
    texture: obj ->
    normalMap: obj voption ->
      bool

/// <summary>
/// A deferred 2D renderer that sorts commands by layer and executes them
/// via pattern matching on <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/>.
/// </summary>
/// <remarks>
/// <para>
/// Commands are accumulated each frame via the <c>view</c> function into a
/// <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/>, sorted by layer, then executed
/// in order through a MonoGame <c>SpriteBatch</c> paired with a <c>PrimitiveBatch</c>.
/// </para>
/// <para>
/// The renderer owns one <c>SpriteBatch</c> and one <c>PrimitiveBatch</c> (created lazily
/// from the <c>GraphicsDevice</c> registered in the <see cref="T:Mibo.Elmish.GameContext"/>).
/// State-transition commands (<c>BeginCamera</c>, <c>EndCamera</c>, <c>DrawImmediate</c>,
/// <c>BeginShader</c>, <c>BeginTarget</c>, <c>SetBlend</c>, <c>SetScissor</c>, etc.)
/// flush both batches and re-open them with updated settings.
/// </para>
/// <para>
/// Register via <c>Program.withRenderer</c>:
/// <code lang="fsharp">
/// Program.mkProgram init update
/// |> Program.withRenderer(fun () -> Renderer2D.create view)
/// </code>
/// </para>
/// </remarks>
/// <typeparam name="Model">The application model type, passed to the view function.</typeparam>
type Renderer2D<'Model> =
  new:
    view: (GameContext -> 'Model -> RenderBuffer2D -> unit) *
    config: Renderer2DConfig ->
      Renderer2D<'Model>

  interface IRenderer<'Model>
  interface IDisposable

/// <summary>Convenience constructors for <see cref="T:Mibo.Elmish.Graphics2D.Renderer2D`1"/></summary>
module Renderer2D =
  /// <summary>
  /// Creates a renderer with default configuration (black clear color).
  /// </summary>
  /// <param name="view">
  /// The view function that populates the render buffer each frame.
  /// Receives the game context, current model, and a mutable buffer.
  /// </param>
  val create:
    view: (GameContext -> 'Model -> RenderBuffer2D -> unit) -> IRenderer<'Model>

  /// <summary>
  /// Creates a renderer with custom configuration.
  /// </summary>
  /// <param name="config">The renderer configuration.</param>
  /// <param name="view">
  /// The view function that populates the render buffer each frame.
  /// Receives the game context, current model, and a mutable buffer.
  /// </param>
  val createWith:
    config: Renderer2DConfig ->
    view: (GameContext -> 'Model -> RenderBuffer2D -> unit) ->
      IRenderer<'Model>
