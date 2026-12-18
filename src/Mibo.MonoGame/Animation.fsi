namespace Mibo.Animation

open System
open System.Collections.Generic
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open Mibo.Elmish

/// <summary>A 2D point with integer coordinates.</summary>
[<Struct>]
type Point = {
  X: int
  Y: int
} with

  static member Zero: Point

/// <summary>
/// A single animation with pre-computed frame rectangles.
/// </summary>
/// <remarks>
/// This struct is designed for cache-friendly access during the hot path.
/// Users can construct these from any source format.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation = {
  Frames: Rectangle[]
  FrameDuration: float32
  Loop: bool
}

/// <summary>
/// Definition for an animation in a grid-based sprite sheet.
/// </summary>
/// <remarks>
/// Use this with SpriteSheet.fromGrid for self-documenting animation definitions.
/// </remarks>
[<Struct>]
type GridAnimationDef = {
  Name: string
  Row: int
  StartCol: int
  FrameCount: int
  Fps: float32
  Loop: bool
}

/// <summary>
/// A loaded sprite sheet with texture and named animations.
/// </summary>
/// <remarks>
/// Uses Dictionary for O(1) runtime lookup of animations by name.
/// The AnimationsByIndex array enables index-based access for zero-allocation updates.
/// </remarks>
type SpriteSheet = {
  Texture: Texture2D
  NormalMap: Texture2D voption
  Animations: IReadOnlyDictionary<string, Animation>
  AnimationsByIndex: Animation[]
  AnimationIndices: IReadOnlyDictionary<string, int>
  Origin: Vector2
  FrameSize: Point
}

/// <summary>
/// Runtime state for a playing animation.
/// </summary>
/// <remarks>
/// This is a small struct designed for zero-allocation updates.
/// Store this in your Elmish model for each animated entity.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AnimatedSprite = {
  Sheet: SpriteSheet
  AnimationIndex: int
  CurrentFrame: int
  TimeInFrame: float32
  Finished: bool
  FlipX: bool
  FlipY: bool
  Color: Color
  Scale: float32
  Rotation: float32
}

module Animation =
  /// <summary>Get the total duration of an animation in seconds.</summary>
  val inline duration: anim: Animation -> float32

/// <summary>
/// Functions for creating sprite sheets from various sources.
/// </summary>
/// <remarks>These are factory functions intended for use at initialization time.</remarks>
module SpriteSheet =
  /// <summary>Create a sprite sheet from explicit frame rectangles.</summary>
  val fromFrames:
    texture: Texture2D ->
    origin: Vector2 ->
    animations: struct (string * Animation) array ->
      SpriteSheet

  /// <summary>Add a normal map to an existing sprite sheet.</summary>
  val withNormalMap: nm: Texture2D -> sheet: SpriteSheet -> SpriteSheet

  /// <summary>Create a sprite sheet from a uniform grid layout.</summary>
  val fromGrid:
    texture: Texture2D ->
    frameWidth: int ->
    frameHeight: int ->
    columns: int ->
    animations: GridAnimationDef array ->
      SpriteSheet

  /// <summary>Create a single-animation sprite sheet.</summary>
  val single:
    texture: Texture2D ->
    frames: Rectangle array ->
    fps: float32 ->
    loop: bool ->
      SpriteSheet

  /// <summary>Create a sprite sheet for a single static frame (no animation).</summary>
  val static': texture: Texture2D -> sourceRect: Rectangle -> SpriteSheet

  /// <summary>
  /// Try to get the index for an animation name.
  /// </summary>
  /// <remarks>Use at load time to resolve animation names to indices for zero-allocation playback.</remarks>
  val inline tryGetAnimationIndex:
    name: string -> sheet: SpriteSheet -> int voption

  /// <summary>Get the list of animation names in this sheet.</summary>
  val animationNames: sheet: SpriteSheet -> string seq

/// <summary>
/// Functions for creating, updating, and drawing animated sprites.
/// </summary>
/// <remarks>Update functions are designed for zero allocations during the game loop.</remarks>
module AnimatedSprite =
  /// <summary>Create a new animated sprite starting on the specified animation.</summary>
  val create: sheet: SpriteSheet -> animationName: string -> AnimatedSprite

  /// <summary>Create with initial visual properties.</summary>
  val createWith:
    sheet: SpriteSheet ->
    animationName: string ->
    color: Color ->
    scale: float32 ->
      AnimatedSprite

  /// <summary>Play an animation by name. Does string lookup only when actually changing.</summary>
  val play: animationName: string -> sprite: AnimatedSprite -> AnimatedSprite
  /// <summary>
  /// Play by animation index (zero string allocation).
  /// </summary>
  /// <remarks>For maximum performance, resolve animation names to indices once at load time.</remarks>
  val playByIndex: animIndex: int -> sprite: AnimatedSprite -> AnimatedSprite

  /// <summary>Play animation only if not already playing it.</summary>
  val playIfNot:
    animationName: string -> sprite: AnimatedSprite -> AnimatedSprite

  /// <summary>Force restart the current animation from the beginning.</summary>
  val restart: sprite: AnimatedSprite -> AnimatedSprite
  /// <summary>
  /// Advance the animation by delta time.
  /// </summary>
  /// <remarks>Call from your Elmish update function each frame.</remarks>
  val update: deltaSeconds: float32 -> sprite: AnimatedSprite -> AnimatedSprite
  /// <summary>Get the current source rectangle for rendering.</summary>
  val inline currentSource: sprite: AnimatedSprite -> Rectangle
  /// <summary>Is the current animation finished? (always false for looping animations).</summary>
  val inline isFinished: sprite: AnimatedSprite -> bool
  /// <summary>Is currently playing the specified animation?</summary>
  val isPlaying: animName: string -> sprite: AnimatedSprite -> bool
  /// <summary>Get the total duration of the current animation.</summary>
  val inline duration: sprite: AnimatedSprite -> float32
  val inline withColor: color: Color -> sprite: AnimatedSprite -> AnimatedSprite

  val inline withScale:
    scale: float32 -> sprite: AnimatedSprite -> AnimatedSprite

  val inline withRotation:
    rotation: float32 -> sprite: AnimatedSprite -> AnimatedSprite

  val inline flipX: sprite: AnimatedSprite -> AnimatedSprite
  val inline flipY: sprite: AnimatedSprite -> AnimatedSprite
  val inline facingLeft: sprite: AnimatedSprite -> AnimatedSprite
  val inline facingRight: sprite: AnimatedSprite -> AnimatedSprite
