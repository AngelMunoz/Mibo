namespace Mibo.Elmish.Graphics2D

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish
open Mibo.Elmish.Graphics2D.Lighting

/// <summary>
/// Pipe-friendly drawing DSL. Each function takes a <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/>
/// as its last argument, adds the corresponding command, and returns the buffer for chaining.
/// </summary>
/// <remarks>
/// <para>
/// Commands are built via <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/> and added to the buffer.
/// Partial application of styling parameters (layer, color) is supported — bind
/// them once and reuse across multiple draw calls.
/// </para>
/// <para>
/// Usage:
/// <code lang="fsharp">
/// buffer
/// |> Draw.beginCamera 0&lt;RenderLayer&gt; worldCamera
/// |> Draw.fillRect (10&lt;RenderLayer&gt;, Color.Red) groundRect
/// |> Draw.fillCircle (10&lt;RenderLayer&gt;, Color.Blue) (center, radius)
/// |> Draw.line (5&lt;RenderLayer&gt;, Color.Green) (p1, p2)
/// |> Draw.endCamera 1000&lt;RenderLayer&gt;
/// |> Draw.drop
/// </code>
/// </para>
/// </remarks>
[<System.Obsolete("Draw is deprecated; use the new Mibo.Elmish.Graphics API instead.")>]
module Draw =
  /// <summary>Draws a sprite from a pre-configured SpriteState.</summary>
  val inline sprite:
    state: SpriteState -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Draws text from a pre-configured TextState.</summary>
  val inline text: state: TextState -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Filled rectangle. (layer, color) can be partially applied.</summary>
  val inline fillRect:
    layer: int<RenderLayer> * color: Color ->
      rect: Rectangle ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Rectangle outline with thickness. (layer, color, thickness) can be partially applied.</summary>
  val inline rectOutline:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      rect: Rectangle ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Filled rounded rectangle. (layer, color, roundness, segments) can be partially applied.</summary>
  val inline fillRectRounded:
    layer: int<RenderLayer> * color: Color * roundness: float32 * segments: int ->
      rect: Rectangle ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Rounded rectangle outline with thickness. (layer, color, roundness, segments, thickness) can be partially applied.</summary>
  val inline rectRoundedOutline:
    layer: int<RenderLayer> *
    color: Color *
    roundness: float32 *
    segments: int *
    thickness: float32 ->
      rect: Rectangle ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Vertical gradient rectangle. (layer) can be partially applied.</summary>
  val inline rectGradientV:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int * top: Color * bottom: Color ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Horizontal gradient rectangle. (layer) can be partially applied.</summary>
  val inline rectGradientH:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int * left: Color * right: Color ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>4-corner gradient rectangle. (layer) can be partially applied.</summary>
  val inline rectGradient:
    layer: int<RenderLayer> ->
    rect: Rectangle * tl: Color * bl: Color * tr: Color * br: Color ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Filled circle. (layer, color) can be partially applied.</summary>
  val inline fillCircle:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * radius: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Circle outline. (layer, color) can be partially applied.</summary>
  val inline circleOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * radius: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Filled circle sector (pie slice). (layer, color) can be partially applied.</summary>
  val inline circleSector:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      radius: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Circle sector outline. (layer, color) can be partially applied.</summary>
  val inline circleSectorOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      radius: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Gradient circle. (layer) can be partially applied.</summary>
  val inline circleGradient:
    layer: int<RenderLayer> ->
    centerX: int * centerY: int * radius: float32 * inner: Color * outer: Color ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Filled ring / arc. (layer, color) can be partially applied.</summary>
  val inline fillRing:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      innerR: float32 *
      outerR: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Ring / arc outline. (layer, color) can be partially applied.</summary>
  val inline ringOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      innerR: float32 *
      outerR: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Filled ellipse. (layer, color) can be partially applied.</summary>
  val inline fillEllipse:
    layer: int<RenderLayer> * color: Color ->
      centerX: int * centerY: int * radiusH: float32 * radiusV: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Ellipse outline. (layer, color) can be partially applied.</summary>
  val inline ellipseOutline:
    layer: int<RenderLayer> * color: Color ->
      centerX: int * centerY: int * radiusH: float32 * radiusV: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>1-pixel line. (layer, color) can be partially applied.</summary>
  val inline line:
    layer: int<RenderLayer> * color: Color ->
      start: Vector2 * finish: Vector2 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Line with custom thickness. (layer, color, thickness) can be partially applied.</summary>
  val inline lineThick:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      start: Vector2 * finish: Vector2 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Connected line segments. (layer, color) can be partially applied.</summary>
  val inline lineStrip:
    layer: int<RenderLayer> * color: Color ->
      points: Vector2 array ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Quadratic bezier curve. (layer, color, thickness) can be partially applied.</summary>
  val inline bezier:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      start: Vector2 * control: Vector2 * finish: Vector2 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Filled triangle from 3 vertices. (layer, color) can be partially applied.</summary>
  val inline triangle:
    layer: int<RenderLayer> * color: Color ->
      v1: Vector2 * v2: Vector2 * v3: Vector2 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Filled triangle fan. (layer, color) can be partially applied.</summary>
  val inline triangleFan:
    layer: int<RenderLayer> * color: Color ->
      points: Vector2 array ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Filled triangle strip. (layer, color) can be partially applied.</summary>
  val inline triangleStrip:
    layer: int<RenderLayer> * color: Color ->
      points: Vector2 array ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Filled regular polygon. (layer, color) can be partially applied.</summary>
  val inline fillPoly:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * sides: int * radius: float32 * rotation: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Regular polygon outline with thickness. (layer, color, thickness) can be partially applied.</summary>
  val inline polyOutline:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      center: Vector2 * sides: int * radius: float32 * rotation: float32 ->
        buffer: RenderBuffer2D ->
          RenderBuffer2D

  /// <summary>Begins a 2D camera transform. (layer) can be partially applied.</summary>
  val inline beginCamera:
    layer: int<RenderLayer> ->
    camera: Camera2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Begins a 2D camera with viewport/clear config. (layer) can be partially applied.</summary>
  val inline beginCameraWith:
    layer: int<RenderLayer> ->
    config: Camera2DConfig ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Ends the current 2D camera transform.</summary>
  val inline endCamera:
    layer: int<RenderLayer> -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Begins a custom shader/effect block. (layer) can be partially applied.</summary>
  val inline beginShader:
    layer: int<RenderLayer> ->
    shader: Effect ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Ends the current shader block.</summary>
  val inline endShader:
    layer: int<RenderLayer> -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Begins rendering to a render target. (layer) can be partially applied.</summary>
  val inline beginTarget:
    layer: int<RenderLayer> ->
    target: RenderTarget2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Ends the current render target and resumes back-buffer rendering.</summary>
  val inline endTarget:
    layer: int<RenderLayer> -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Sets the active blend mode. (layer) can be partially applied.</summary>
  val inline setBlend:
    layer: int<RenderLayer> ->
    mode: BlendMode ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Sets the sampler state (e.g. <c>SamplerState.PointClamp</c>) for subsequent
  /// sprites — useful to stop tile-atlas bleeding. (layer) can be partially applied.
  /// MonoGame only.</summary>
  val inline setSamplerState:
    layer: int<RenderLayer> ->
    sampler: SamplerState ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Enables a scissor rectangle. (layer) can be partially applied.</summary>
  val inline setScissor:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Disables the scissor rectangle.</summary>
  val inline clearScissor:
    layer: int<RenderLayer> -> buffer: RenderBuffer2D -> RenderBuffer2D

  /// <summary>Sets the default line width for thick line primitives.</summary>
  val inline setLineWidth:
    layer: int<RenderLayer> ->
    width: float32 ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Sets the device viewport. (layer) can be partially applied.</summary>
  val inline setViewport:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>
  /// Flushes the SpriteBatch, exits camera, runs the action, then restores state.
  /// (layer) can be partially applied.
  /// </summary>
  val inline drawImmediate:
    layer: int<RenderLayer> ->
    action: (unit -> unit) ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Clears the current framebuffer to the given color.</summary>
  val inline clear:
    layer: int<RenderLayer> ->
    color: Color ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Adds a batched particle render command to the buffer.</summary>
  val inline particles:
    layer: int<RenderLayer> ->
    texture: Texture2D ->
    particleData: Particle2D array ->
    particleCount: int ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>
  /// Enqueues a model-aware post-process pass. The action runs once, after the whole scene
  /// renders to an offscreen target; it receives a <see cref="T:Mibo.Elmish.Graphics2D.PostProcessContext2D"/>
  /// carrying the scene texture, the device, and a fullscreen quad. The action binds its own
  /// effect, sets model-derived parameters, binds <c>Source</c> to the sampler, and calls
  /// <c>Quad.Draw(effect)</c>. Emit it conditionally from the view based on game state. Chain
  /// multiple passes — they ping-pong in buffer order, the last drawing to the back-buffer.
  /// </summary>
  /// <param name="action">Invoked once per frame with the post-process context.</param>
  val inline postProcess:
    [<InlineIfLambda>] action: (PostProcessContext2D -> unit) ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>
  /// Terminal function that discards the buffer, silencing the unused-value warning.
  /// Does nothing.
  /// </summary>
  val inline drop: _buffer: RenderBuffer2D -> unit
