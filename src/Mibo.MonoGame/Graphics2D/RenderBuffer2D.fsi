namespace Mibo.Elmish.Graphics2D

open System
open System.Buffers

/// <summary>
/// An allocation-free buffer for 2D render commands, sorted by layer.
/// </summary>
/// <remarks>
/// Commands are accumulated each frame via <see cref="M:Mibo.Elmish.Graphics2D.RenderBuffer2D.Add"/>,
/// sorted by layer, then executed in order via pattern matching.
/// Uses <see cref="T:System.Buffers.ArrayPool`1"/> for the backing store to avoid per-frame
/// heap allocations.
///
/// The buffer is designed to be cleared and repopulated each frame.
/// <see cref="M:Mibo.Elmish.Graphics2D.RenderBuffer2D.Clear"/> resets the count
/// without deallocating the internal array.
/// </remarks>
type RenderBuffer2D =
  new: ?capacity: int -> RenderBuffer2D
  /// <summary>The number of commands currently in the buffer.</summary>
  member Count: int
  /// <summary>
  /// Number of <c>PostProcess</c> commands added since the last <c>Clear</c>. Lets a renderer
  /// skip the post-process drain (and its per-frame allocation) when the view emits none.
  /// </summary>
  member PostProcessCount: int
  /// <summary>Gets the command at the specified index.</summary>
  member Item: i: int -> Command2D
  /// <summary>Adds a render command to the buffer.</summary>
  member Add: cmd: Command2D -> unit
  /// <summary>
  /// Clears all commands from the buffer without deallocating the backing array.
  /// Call this at the start of each frame before populating with new commands.
  /// </summary>
  member Clear: unit -> unit
  /// <summary>
  /// Sorts commands by layer in ascending order, preserving insertion order for same-layer commands.
  /// Uses precomputed int64 keys (layer in high 32 bits, insertion index in low 32 bits) to avoid
  /// repeated pattern matching during comparisons and guarantee stable sort.
  /// Must be called after <see cref="M:Mibo.Elmish.Graphics2D.RenderBuffer2D.Clear"/>
  /// and population, before iteration.
  /// </summary>
  member Sort: unit -> unit
  interface IDisposable


// ─────────────────────────────────────────────────────────────────────────────
// Fluent Draw DSL witnesses (backing Mibo.Elmish.Graphics.Draw).
//
// One `member inline` per Core Draw member: convert neutral types (Mibo.Color,
// System.Numerics vectors, float rects) to XNA types and construct the
// Command2D case directly — no dependency on the piped DSL or the Command2D
// builder module. Everything is inline — the layer erases at the call site.
// Augmentations must live in the buffer's own file: the SRTP solver only
// considers extension members in the type's declaration group.
// ─────────────────────────────────────────────────────────────────────────────

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open System.Numerics
open Mibo.Animation
open Mibo.Elmish
open Mibo.Elmish.Graphics2D.Lighting
open Mibo

/// <summary>Inline XNA conversions for the witness surface.</summary>
module internal DrawWitnessConvert =
  val inline v2: v: Vector2 -> Microsoft.Xna.Framework.Vector2

  val inline rect:
    x: float32 -> y: float32 -> w: float32 -> h: float32 -> Rectangle

  val inline color: c: Color -> Microsoft.Xna.Framework.Color

/// <summary>SRTP witnesses backing <see cref="T:Mibo.Elmish.Graphics.Draw"/> on the MonoGame 2D buffer.</summary>
type RenderBuffer2D with
  member inline AddSpriteState: state: SpriteState -> unit
  member inline AddTextState: state: TextState -> unit

  /// size→Scale; spacing DROPPED (SpriteBatch has no per-draw spacing) — the
  /// documented semantic adaptation for the differing TextState shapes.
  member inline AddText:
    font: SpriteFont *
    text: string *
    position: Vector2 *
    size: float32 *
    _spacing: float32 *
    tint: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillRect:
    x: float32 *
    y: float32 *
    w: float32 *
    h: float32 *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddRectOutline:
    x: float32 *
    y: float32 *
    w: float32 *
    h: float32 *
    color: Color *
    thickness: float32 *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillRectRounded:
    x: float32 *
    y: float32 *
    w: float32 *
    h: float32 *
    color: Color *
    roundness: float32 *
    segments: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddRectRoundedOutline:
    x: float32 *
    y: float32 *
    w: float32 *
    h: float32 *
    color: Color *
    roundness: float32 *
    segments: int *
    thickness: float32 *
    layer: int<RenderLayer> ->
      unit

  member inline AddRectGradientV:
    x: int *
    y: int *
    w: int *
    h: int *
    top: Color *
    bottom: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddRectGradientH:
    x: int *
    y: int *
    w: int *
    h: int *
    left: Color *
    right: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddRectGradient:
    x: float32 *
    y: float32 *
    w: float32 *
    h: float32 *
    tl: Color *
    bl: Color *
    tr: Color *
    br: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillCircle:
    center: Vector2 * radius: float32 * color: Color * layer: int<RenderLayer> ->
      unit

  member inline AddCircleOutline:
    center: Vector2 * radius: float32 * color: Color * layer: int<RenderLayer> ->
      unit

  member inline AddCircleSector:
    center: Vector2 *
    radius: float32 *
    startAngle: float32 *
    endAngle: float32 *
    color: Color *
    segments: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddCircleSectorOutline:
    center: Vector2 *
    radius: float32 *
    startAngle: float32 *
    endAngle: float32 *
    color: Color *
    segments: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddCircleGradient:
    centerX: int *
    centerY: int *
    radius: float32 *
    inner: Color *
    outer: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillRing:
    center: Vector2 *
    innerR: float32 *
    outerR: float32 *
    startAngle: float32 *
    endAngle: float32 *
    color: Color *
    segments: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddRingOutline:
    center: Vector2 *
    innerR: float32 *
    outerR: float32 *
    startAngle: float32 *
    endAngle: float32 *
    color: Color *
    segments: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillEllipse:
    centerX: int *
    centerY: int *
    radiusH: float32 *
    radiusV: float32 *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddEllipseOutline:
    centerX: int *
    centerY: int *
    radiusH: float32 *
    radiusV: float32 *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddLine:
    start: Vector2 * finish: Vector2 * color: Color * layer: int<RenderLayer> ->
      unit

  member inline AddLineThick:
    start: Vector2 *
    finish: Vector2 *
    color: Color *
    thickness: float32 *
    layer: int<RenderLayer> ->
      unit

  member inline AddLineStrip:
    points: Microsoft.Xna.Framework.Vector2 array *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddBezier:
    start: Vector2 *
    control: Vector2 *
    finish: Vector2 *
    color: Color *
    thickness: float32 *
    layer: int<RenderLayer> ->
      unit

  member inline AddTriangle:
    v1: Vector2 *
    v2: Vector2 *
    v3: Vector2 *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddTriangleFan:
    points: Microsoft.Xna.Framework.Vector2 array *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddTriangleStrip:
    points: Microsoft.Xna.Framework.Vector2 array *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddFillPoly:
    center: Vector2 *
    sides: int *
    radius: float32 *
    rotation: float32 *
    color: Color *
    layer: int<RenderLayer> ->
      unit

  member inline AddPolyOutline:
    center: Vector2 *
    sides: int *
    radius: float32 *
    rotation: float32 *
    color: Color *
    thickness: float32 *
    layer: int<RenderLayer> ->
      unit

  member inline AddBeginCamera:
    camera: Camera2D * layer: int<RenderLayer> -> unit

  member inline AddBeginCameraConfig:
    config: Camera2DConfig * layer: int<RenderLayer> -> unit

  member inline AddEndCamera: layer: int<RenderLayer> -> unit
  member inline AddBeginShader: shader: Effect * layer: int<RenderLayer> -> unit
  member inline AddEndShader: layer: int<RenderLayer> -> unit

  member inline AddBeginTarget:
    target: RenderTarget2D * layer: int<RenderLayer> -> unit

  member inline AddEndTarget: layer: int<RenderLayer> -> unit
  member inline AddSetBlend: mode: BlendMode * layer: int<RenderLayer> -> unit

  /// MonoGame-only witness — the Core Draw.SetSamplerState member has no
  /// raylib counterpart; capability gating via witness presence.
  member inline AddSamplerState:
    sampler: SamplerState * layer: int<RenderLayer> -> unit

  member inline AddSetScissor:
    x: int * y: int * w: int * h: int * layer: int<RenderLayer> -> unit

  member inline AddClearScissor: layer: int<RenderLayer> -> unit

  member inline AddSetLineWidth:
    width: float32 * layer: int<RenderLayer> -> unit

  member inline AddSetViewport:
    x: int * y: int * w: int * h: int * layer: int<RenderLayer> -> unit

  member inline AddDrawImmediate:
    [<InlineIfLambda>] action: (unit -> unit) * layer: int<RenderLayer> -> unit

  member inline AddClear: color: Color * layer: int<RenderLayer> -> unit

  member inline AddPostProcess:
    [<InlineIfLambda>] action: (PostProcessContext2D -> unit) -> unit

  member inline AddParticles:
    texture: Texture2D *
    particles: Particle2D array *
    count: int *
    layer: int<RenderLayer> ->
      unit

  member inline AddSetAmbient:
    lightCtx: LightContext2D * color: Color * layer: int<RenderLayer> -> unit

  member inline AddPointLight:
    lightCtx: LightContext2D * light: PointLight2D * layer: int<RenderLayer> ->
      unit

  member inline AddDirectionalLightState:
    lightCtx: LightContext2D *
    light: DirectionalLight2D *
    layer: int<RenderLayer> ->
      unit

  member inline AddDirectionalLight:
    lightCtx: LightContext2D *
    direction: Vector2 *
    color: Color *
    intensity: float32 *
    castsShadows: bool *
    layer: int<RenderLayer> ->
      unit

  member inline AddOccluder:
    lightCtx: LightContext2D * occluder: Occluder2D * layer: int<RenderLayer> ->
      unit

  member inline AddLitSprite:
    lightCtx: LightContext2D * sprite: SpriteState -> unit

  member inline AddLitAnimatedSprite:
    lightCtx: LightContext2D *
    dest: Rectangle *
    animSprite: AnimatedSprite *
    layer: int<RenderLayer> ->
      unit

  member inline AddEndLighting:
    lightCtx: LightContext2D * layer: int<RenderLayer> -> unit

  member inline AddEnableShadows:
    lightCtx: LightContext2D * layer: int<RenderLayer> -> unit

  member inline AddDisableShadows:
    lightCtx: LightContext2D * layer: int<RenderLayer> -> unit
