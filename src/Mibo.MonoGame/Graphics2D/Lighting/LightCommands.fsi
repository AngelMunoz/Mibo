namespace Mibo.Elmish.Graphics2D.Lighting

open Microsoft.Xna.Framework
open Mibo.Animation
open Mibo.Elmish.Graphics2D

/// <summary>
/// Factory functions that create lighting <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/> values.
/// Light-accumulation commands mutate the <see cref="T:Mibo.Elmish.Graphics2D.Lighting.LightContext2D"/>
/// eagerly and return a <c>NoopLight</c> purely for layer-sort ordering.
/// </summary>
module LightCommands =
  /// <summary>Sets the ambient light color. Mutates the context eagerly.</summary>
  val inline setAmbient:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> * ambient: AmbientLight2D ->
      Command2D

  /// <summary>Adds a point light. Mutates the context eagerly.</summary>
  val inline addPointLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: PointLight2D ->
      Command2D

  /// <summary>Adds a directional light. Mutates the context eagerly.</summary>
  val inline addDirectionalLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: DirectionalLight2D ->
      Command2D

  /// <summary>Adds an occluder segment. Mutates the context eagerly.</summary>
  val inline addOccluder:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    occluder: Occluder2D ->
      Command2D

  /// <summary>Creates a lit-sprite command.</summary>
  val inline litSprite:
    lightCtx: LightContext2D -> sprite: SpriteState -> Command2D

  /// <summary>
  /// Draws an animated sprite with the current lighting state.
  /// Automatically extracts texture, source rect, origin, rotation, color,
  /// and normal map from the AnimatedSprite and its SpriteSheet.
  /// Handles FlipX/FlipY by negating the source rect width/height.
  /// </summary>
  val inline litAnimatedSprite:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    dest: Rectangle ->
    animSprite: AnimatedSprite ->
      Command2D

  /// <summary>Ends the current lighting block, marking uniforms dirty.</summary>
  val inline endLighting:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

  /// <summary>Enables shadows. Mutates the context eagerly.</summary>
  val inline enableShadows:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

  /// <summary>Disables shadows. Mutates the context eagerly.</summary>
  val inline disableShadows:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

/// <summary>
/// Pipe-friendly DSL for lighting commands. Each function takes a
/// <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/> as the last argument,
/// adds the command, and returns the buffer for chaining.
/// </summary>
[<System.Obsolete("LightDraw is deprecated; use the new Mibo.Elmish.Graphics API instead.")>]
module LightDraw =
  /// <summary>Sets the ambient light color.</summary>
  val inline setAmbient:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> * ambient: AmbientLight2D ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  /// <summary>Adds a point light.</summary>
  val inline addPointLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: PointLight2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Adds a directional light.</summary>
  val inline addDirectionalLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: DirectionalLight2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Adds an occluder segment.</summary>
  val inline addOccluder:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    occluder: Occluder2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Draws a lit sprite.</summary>
  val inline litSprite:
    lightCtx: LightContext2D ->
    sprite: SpriteState ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Draws a lit animated sprite.</summary>
  val inline litAnimatedSprite:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    dest: Rectangle ->
    animSprite: AnimatedSprite ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Ends the current lighting block.</summary>
  val inline endLighting:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Enables shadows.</summary>
  val inline enableShadows:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  /// <summary>Disables shadows.</summary>
  val inline disableShadows:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D
