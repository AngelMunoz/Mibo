namespace Mibo.Elmish.Graphics2D

open System
open System.Numerics
open Raylib_cs
open Mibo.Elmish
open Mibo.Elmish.Graphics2D.Lighting

/// <summary>State required to render a 2D sprite via DrawTexturePro.</summary>
[<NoComparison>]
[<Struct>]
type SpriteState = {
  Texture: Texture2D
  Dest: Rectangle
  Source: Rectangle
  Origin: Vector2
  Rotation: float32
  Color: Color
  Layer: int<RenderLayer>
  /// <summary>Optional normal map texture for per-pixel lighting. When present,
  /// the lit shader samples this to compute diffuse lighting per pixel.</summary>
  NormalMap: Texture2D voption
}

/// <summary>
/// Closed set of 2D render commands. Stored in <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/>
/// and dispatched via pattern matching — no interface boxing.
/// </summary>
[<NoComparison>]
[<RequireQualifiedAccess; Struct>]
type Command2D =
  // Sprite & Text
  | Sprite of
    spriteTexture: Texture2D *
    spriteDest: Rectangle *
    spriteSource: Rectangle *
    spriteOrigin: Vector2 *
    spriteRotation: float32 *
    spriteColor: Color *
    layer: int<RenderLayer>
  | Text of
    textFont: Font *
    textValue: string *
    textPosition: Vector2 *
    textFontSize: float32 *
    textSpacing: float32 *
    textColor: Color *
    layer: int<RenderLayer>
  // Rectangles
  | FillRect of fillRect: Rectangle * fillColor: Color * layer: int<RenderLayer>
  | RectOutline of
    outlineRect: Rectangle *
    outlineThickness: float32 *
    outlineColor: Color *
    layer: int<RenderLayer>
  | FillRectRounded of
    roundedRect: Rectangle *
    roundedFillRoundness: float32 *
    roundedFillSegments: int *
    roundedFillColor: Color *
    layer: int<RenderLayer>
  | RectRoundedOutline of
    roundedOutlineRect: Rectangle *
    roundedOutlineRoundness: float32 *
    roundedOutlineSegments: int *
    roundedOutlineThickness: float32 *
    roundedOutlineColor: Color *
    layer: int<RenderLayer>
  | RectGradientV of
    gradVX: int *
    gradVY: int *
    gradVW: int *
    gradVH: int *
    gradVTop: Color *
    gradVBottom: Color *
    layer: int<RenderLayer>
  | RectGradientH of
    gradHX: int *
    gradHY: int *
    gradHW: int *
    gradHH: int *
    gradHLeft: Color *
    gradHRight: Color *
    layer: int<RenderLayer>
  | RectGradient of
    gradRect: Rectangle *
    gradTL: Color *
    gradBL: Color *
    gradTR: Color *
    gradBR: Color *
    layer: int<RenderLayer>
  // Circles & Ellipses
  | FillCircle of
    circleCenter: Vector2 *
    circleRadius: float32 *
    circleColor: Color *
    layer: int<RenderLayer>
  | CircleOutline of
    circleOutCenter: Vector2 *
    circleOutRadius: float32 *
    circleOutColor: Color *
    layer: int<RenderLayer>
  | CircleSector of
    sectorCenter: Vector2 *
    sectorRadius: float32 *
    sectorStartAngle: float32 *
    sectorEndAngle: float32 *
    sectorSegments: int *
    sectorColor: Color *
    layer: int<RenderLayer>
  | CircleSectorOutline of
    sectorOutCenter: Vector2 *
    sectorOutRadius: float32 *
    sectorOutStartAngle: float32 *
    sectorOutEndAngle: float32 *
    sectorOutSegments: int *
    sectorOutColor: Color *
    layer: int<RenderLayer>
  | CircleGradient of
    circleGradCenterX: int *
    circleGradCenterY: int *
    circleGradRadius: float32 *
    circleGradInner: Color *
    circleGradOuter: Color *
    layer: int<RenderLayer>
  | FillRing of
    ringCenter: Vector2 *
    ringInnerR: float32 *
    ringOuterR: float32 *
    ringStartAngle: float32 *
    ringEndAngle: float32 *
    ringSegments: int *
    ringColor: Color *
    layer: int<RenderLayer>
  | RingOutline of
    ringOutCenter: Vector2 *
    ringOutInnerR: float32 *
    ringOutOuterR: float32 *
    ringOutStartAngle: float32 *
    ringOutEndAngle: float32 *
    ringOutSegments: int *
    ringOutColor: Color *
    layer: int<RenderLayer>
  | FillEllipse of
    ellipseCenterX: int *
    ellipseCenterY: int *
    ellipseRadiusH: float32 *
    ellipseRadiusV: float32 *
    ellipseColor: Color *
    layer: int<RenderLayer>
  | EllipseOutline of
    ellipseOutCenterX: int *
    ellipseOutCenterY: int *
    ellipseOutRadiusH: float32 *
    ellipseOutRadiusV: float32 *
    ellipseOutColor: Color *
    layer: int<RenderLayer>
  // Lines & Curves
  | Line of
    lineStart: Vector2 *
    lineFinish: Vector2 *
    lineColor: Color *
    layer: int<RenderLayer>
  | LineThick of
    lineThickStart: Vector2 *
    lineThickFinish: Vector2 *
    lineThickThickness: float32 *
    lineThickColor: Color *
    layer: int<RenderLayer>
  | LineStrip of
    stripPoints: Vector2[] *
    stripColor: Color *
    layer: int<RenderLayer>
  | Bezier of
    bezierStart: Vector2 *
    bezierControl: Vector2 *
    bezierFinish: Vector2 *
    bezierThickness: float32 *
    bezierColor: Color *
    layer: int<RenderLayer>
  // Triangles & Polygons
  | Triangle of
    triV1: Vector2 *
    triV2: Vector2 *
    triV3: Vector2 *
    triColor: Color *
    layer: int<RenderLayer>
  | TriangleFan of
    fanPoints: Vector2[] *
    fanColor: Color *
    layer: int<RenderLayer>
  | TriangleStrip of
    stripTriPoints: Vector2[] *
    stripTriColor: Color *
    layer: int<RenderLayer>
  | FillPoly of
    polyCenter: Vector2 *
    polySides: int *
    polyRadius: float32 *
    polyRotation: float32 *
    polyColor: Color *
    layer: int<RenderLayer>
  | PolyOutline of
    polyOutCenter: Vector2 *
    polyOutSides: int *
    polyOutRadius: float32 *
    polyOutRotation: float32 *
    polyOutThickness: float32 *
    polyOutColor: Color *
    layer: int<RenderLayer>
  // Camera, Shader, Target
  | BeginCamera of beginCameraCam: Camera2D * layer: int<RenderLayer>
  | BeginCameraConfig of config: Camera2DConfig * layer: int<RenderLayer>
  | EndCamera of layer: int<RenderLayer>
  | BeginShader of beginShaderVal: Shader * layer: int<RenderLayer>
  | EndShader of layer: int<RenderLayer>
  | BeginTarget of beginTargetVal: RenderTexture2D * layer: int<RenderLayer>
  | EndTarget of layer: int<RenderLayer>
  // Render State
  | SetBlend of setBlendMode: BlendMode * layer: int<RenderLayer>
  | SetScissor of
    scissorX: int *
    scissorY: int *
    scissorW: int *
    scissorH: int *
    layer: int<RenderLayer>
  | ClearScissor of layer: int<RenderLayer>
  | SetLineWidth of lineWidthVal: float32 * layer: int<RenderLayer>
  | SetViewport of
    viewportX: int *
    viewportY: int *
    viewportW: int *
    viewportH: int *
    layer: int<RenderLayer>
  // Escape Hatches
  | DrawImmediate of action: (unit -> unit) * layer: int<RenderLayer>
  | Clear of clearColor: Color * layer: int<RenderLayer>
  // Lighting
  | NoopLight of layer: int<RenderLayer>
  | LitSprite of litLightCtx: LightContext2D * litSprite: SpriteState
  | EndLighting of endLightingCtx: LightContext2D * layer: int<RenderLayer>
  // Shadow Control
  | EnableShadows of enableShadowsCtx: LightContext2D * layer: int<RenderLayer>
  | DisableShadows of
    disableShadowsCtx: LightContext2D *
    layer: int<RenderLayer>
  // Particles
  | Particle of
    particleTexture: Texture2D *
    particleData: Particle2D[] *
    particleCount: int *
    layer: int<RenderLayer>
  // Post-Process
  | PostProcess of ppAction: (PostProcessContext2D -> unit)

/// <summary>
/// Factory functions that create <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/> values.
/// </summary>
module Command2D =
  /// <summary>State required to render a 2D sprite via DrawTexturePro.</summary>
  /// <summary>State required to render 2D text via raylib's DrawTextEx.</summary>
  [<NoComparison>]
  [<Struct>]
  type TextState = {
    Font: Font
    Text: string
    Position: Vector2
    FontSize: float32
    Spacing: float32
    Color: Color
    Layer: int<RenderLayer>
  }

  val inline sprite: state: SpriteState -> Command2D
  val inline text: state: TextState -> Command2D

  val inline fillRect:
    layer: int<RenderLayer> * color: Color -> rect: Rectangle -> Command2D

  val inline rectOutline:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      rect: Rectangle ->
        Command2D

  val inline fillRectRounded:
    layer: int<RenderLayer> * color: Color * roundness: float32 * segments: int ->
      rect: Rectangle ->
        Command2D

  val inline rectRoundedOutline:
    layer: int<RenderLayer> *
    color: Color *
    roundness: float32 *
    segments: int *
    thickness: float32 ->
      rect: Rectangle ->
        Command2D

  val inline rectGradientV:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int * top: Color * bottom: Color ->
      Command2D

  val inline rectGradientH:
    layer: int<RenderLayer> ->
    x: int * y: int * w: int * h: int * left: Color * right: Color ->
      Command2D

  val inline rectGradient:
    layer: int<RenderLayer> ->
    rect: Rectangle * tl: Color * bl: Color * tr: Color * br: Color ->
      Command2D

  val inline fillCircle:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * radius: float32 ->
        Command2D

  val inline circleOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * radius: float32 ->
        Command2D

  val inline circleSector:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      radius: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        Command2D

  val inline circleSectorOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      radius: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        Command2D

  val inline circleGradient:
    layer: int<RenderLayer> ->
    centerX: int * centerY: int * radius: float32 * inner: Color * outer: Color ->
      Command2D

  val inline fillRing:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      innerR: float32 *
      outerR: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        Command2D

  val inline ringOutline:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 *
      innerR: float32 *
      outerR: float32 *
      startAngle: float32 *
      endAngle: float32 *
      segments: int ->
        Command2D

  val inline fillEllipse:
    layer: int<RenderLayer> * color: Color ->
      centerX: int * centerY: int * radiusH: float32 * radiusV: float32 ->
        Command2D

  val inline ellipseOutline:
    layer: int<RenderLayer> * color: Color ->
      centerX: int * centerY: int * radiusH: float32 * radiusV: float32 ->
        Command2D

  val inline line:
    layer: int<RenderLayer> * color: Color ->
      start: Vector2 * finish: Vector2 ->
        Command2D

  val inline lineThick:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      start: Vector2 * finish: Vector2 ->
        Command2D

  val inline lineStrip:
    layer: int<RenderLayer> * color: Color -> points: Vector2 array -> Command2D

  val inline bezier:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      start: Vector2 * control: Vector2 * finish: Vector2 ->
        Command2D

  val inline triangle:
    layer: int<RenderLayer> * color: Color ->
      v1: Vector2 * v2: Vector2 * v3: Vector2 ->
        Command2D

  val inline triangleFan:
    layer: int<RenderLayer> * color: Color -> points: Vector2 array -> Command2D

  val inline triangleStrip:
    layer: int<RenderLayer> * color: Color -> points: Vector2 array -> Command2D

  val inline fillPoly:
    layer: int<RenderLayer> * color: Color ->
      center: Vector2 * sides: int * radius: float32 * rotation: float32 ->
        Command2D

  val inline polyOutline:
    layer: int<RenderLayer> * color: Color * thickness: float32 ->
      center: Vector2 * sides: int * radius: float32 * rotation: float32 ->
        Command2D

  val inline beginCamera:
    layer: int<RenderLayer> -> camera: Camera2D -> Command2D

  val inline beginCameraConfig:
    layer: int<RenderLayer> -> config: Camera2DConfig -> Command2D

  val inline endCamera: layer: int<RenderLayer> -> Command2D
  val inline beginShader: layer: int<RenderLayer> -> shader: Shader -> Command2D
  val inline endShader: layer: int<RenderLayer> -> Command2D

  val inline beginTarget:
    layer: int<RenderLayer> -> target: RenderTexture2D -> Command2D

  val inline endTarget: layer: int<RenderLayer> -> Command2D
  val inline setBlend: layer: int<RenderLayer> -> mode: BlendMode -> Command2D

  val inline setScissor:
    layer: int<RenderLayer> -> x: int * y: int * w: int * h: int -> Command2D

  val inline clearScissor: layer: int<RenderLayer> -> Command2D

  val inline setLineWidth:
    layer: int<RenderLayer> -> width: float32 -> Command2D

  val inline setViewport:
    layer: int<RenderLayer> -> x: int * y: int * w: int * h: int -> Command2D

  val inline drawImmediate:
    layer: int<RenderLayer> -> action: (unit -> unit) -> Command2D

  val inline clear: layer: int<RenderLayer> -> color: Color -> Command2D

  val inline enableShadows:
    layer: int<RenderLayer> -> lightCtx: LightContext2D -> Command2D

  val inline disableShadows:
    layer: int<RenderLayer> -> lightCtx: LightContext2D -> Command2D

  /// <summary>
  /// Creates a model-aware post-process pass. The action runs once per frame, after the
  /// whole scene renders to an offscreen target; it receives a <see cref="T:Mibo.Elmish.Graphics2D.PostProcessContext2D"/>
  /// with the scene texture and must draw a fullscreen quad of it.
  /// </summary>
  val inline postProcess: action: (PostProcessContext2D -> unit) -> Command2D

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.SpriteState"/>.</summary>
module SpriteState =
  /// <summary>Creates a sprite state with required fields. Defaults: Origin=Zero, Rotation=0, Color=White, Layer=0, NormalMap=None.</summary>
  val create:
    texture: Texture2D * dest: Rectangle * source: Rectangle -> SpriteState

  val inline withOrigin: v: Vector2 -> s: SpriteState -> SpriteState
  val inline withRotation: v: float32 -> s: SpriteState -> SpriteState
  val inline withColor: v: Color -> s: SpriteState -> SpriteState
  val inline withLayer: v: int<RenderLayer> -> s: SpriteState -> SpriteState
  val inline withNormalMap: v: Texture2D -> s: SpriteState -> SpriteState

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.Command2D.TextState"/>.</summary>
module TextState =
  /// <summary>Creates a text state with required fields. Defaults: FontSize=20, Spacing=1, Color=White, Layer=0.</summary>
  val create:
    font: Font * text: string * position: Vector2 -> Command2D.TextState

  val inline withFontSize:
    v: float32 -> s: Command2D.TextState -> Command2D.TextState

  val inline withSpacing:
    v: float32 -> s: Command2D.TextState -> Command2D.TextState

  val inline withColor:
    v: Color -> s: Command2D.TextState -> Command2D.TextState

  val inline withLayer:
    v: int<RenderLayer> -> s: Command2D.TextState -> Command2D.TextState
