namespace Mibo.Elmish.Graphics2D.Lighting

open System.Numerics
open Raylib_cs
open Mibo.Animation
open Mibo.Elmish.Graphics2D

/// <summary>
/// Factory functions for lighting-related render commands.
/// Each function mutates the <see cref="T:Mibo.Elmish.Graphics2D.Lighting.LightContext2D"/> immediately
/// (during view population) and returns a <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/>
/// for layer ordering.
/// </summary>
module LightCommands =
  /// <summary>
  /// Sets the ambient light color for the current frame.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// (lightCtx) can be bound first for partial application.
  /// </summary>
  val inline setAmbient:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> * ambient: AmbientLight2D ->
      Command2D

  /// <summary>
  /// Adds a point light for the current frame.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// </summary>
  val inline addPointLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: PointLight2D ->
      Command2D

  /// <summary>
  /// Adds a directional light for the current frame.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// </summary>
  val inline addDirectionalLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: DirectionalLight2D ->
      Command2D

  /// <summary>
  /// Adds an occluder segment for the current frame. Used by the shadow system.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// </summary>
  val inline addOccluder:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    occluder: Occluder2D ->
      Command2D

  /// <summary>
  /// Draws a sprite with the current lighting state from the given light context.
  /// Activates the lit shader and uploads light uniforms on first call each frame.
  /// The sprite's NormalMap field controls per-pixel lighting when set.
  /// </summary>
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

  /// <summary>
  /// Ends the current lighting pass. Deactivates the lit shader.
  /// Sprites after this point are unlit. Call again to re-enable lighting.
  /// </summary>
  val inline endLighting:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

  /// <summary>
  /// Enables shadow raymarching for subsequent lit sprites in this context.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// </summary>
  val inline enableShadows:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

  /// <summary>
  /// Disables shadow raymarching for subsequent lit sprites in this context.
  /// Occluders are still collected but not uploaded to the shader.
  /// Mutates the light context immediately. The returned command is a layer placeholder.
  /// </summary>
  val inline disableShadows:
    lightCtx: LightContext2D -> layer: int<RenderLayer> -> Command2D

/// <summary>
/// Pipe-friendly lighting draw functions. Each takes a
/// <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/> as the last argument,
/// adds the command, and returns the buffer for chaining.
/// </summary>
[<System.Obsolete("LightDraw is deprecated; use the new Mibo.Elmish.Graphics API instead.")>]
module LightDraw =
  val inline setAmbient:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> * ambient: AmbientLight2D ->
      buffer: RenderBuffer2D ->
        RenderBuffer2D

  val inline addPointLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: PointLight2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline addDirectionalLight:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    light: DirectionalLight2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline addOccluder:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    occluder: Occluder2D ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline litSprite:
    lightCtx: LightContext2D ->
    sprite: SpriteState ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline litAnimatedSprite:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    dest: Rectangle ->
    animSprite: AnimatedSprite ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline endLighting:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline enableShadows:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D

  val inline disableShadows:
    lightCtx: LightContext2D ->
    layer: int<RenderLayer> ->
    buffer: RenderBuffer2D ->
      RenderBuffer2D
