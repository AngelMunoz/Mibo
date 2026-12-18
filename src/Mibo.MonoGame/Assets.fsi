namespace Mibo.Elmish

open System
open System.Collections.Generic
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Audio
open Microsoft.Xna.Framework.Content
open Microsoft.Xna.Framework.Graphics
open Assimp
open Mibo.Animation

/// <summary>
/// Per-game asset loader/cache service for the MonoGame backend.
/// </summary>
/// <remarks>
/// Provides cached loading for textures, fonts, sounds, models, effects,
/// and 3D animation clips via the MonoGame content pipeline. Extends
/// <see cref="T:Mibo.Elmish.IAssetCache"/> so portable code can cache custom
/// assets without referencing a backend.
/// </remarks>
/// <example>
/// <code>
/// let assets = GameContext.getService&lt;IAssets&gt; ctx
/// let tex = assets.Texture "sprites/player"
/// let font = assets.Font "fonts/main"
/// let clips = assets.ModelAnimations "assets/character.glb"
/// </code>
/// </example>
type IAssets =
  inherit IAssetCache

  /// <summary>Loads and caches a <see cref="T:Microsoft.Xna.Framework.Graphics.Texture2D"/> from the content pipeline.</summary>
  abstract Texture: path: string -> Texture2D

  /// <summary>Loads and caches a <see cref="T:Microsoft.Xna.Framework.Graphics.SpriteFont"/> from the content pipeline.</summary>
  abstract Font: path: string -> SpriteFont

  /// <summary>Loads and caches a <see cref="T:Microsoft.Xna.Framework.Audio.SoundEffect"/> from the content pipeline.</summary>
  abstract Sound: path: string -> SoundEffect

  /// <summary>Loads and caches a 3D <see cref="T:Microsoft.Xna.Framework.Graphics.Model"/> from the content pipeline.</summary>
  abstract Model: path: string -> Model

  /// <summary>Loads and caches an <see cref="T:Microsoft.Xna.Framework.Graphics.Effect"/> from the content pipeline.</summary>
  abstract Effect: path: string -> Effect

  /// <summary>
  /// Loads and caches 3D animation clips from a raw model file
  /// (.glb/.gltf/.fbx/.dae/.blend/etc.) via Assimp at runtime.
  /// </summary>
  /// <remarks>
  /// The MonoGame content pipeline does not preserve animation data in XNB,
  /// so clips are loaded directly from the raw model file via AssimpNetter.
  /// The <paramref name="path"/> is a filesystem path (relative to the
  /// <c>ContentManager.RootDirectory</c> or the working directory), NOT a
  /// content-pipeline XNB path. The caller MUST ensure the raw model file is
  /// copied to the output directory (e.g. <c>&lt;CopyToOutputDirectory&gt;</c>
  /// in the .fsproj). Returns an empty clip set if the file has no animations.
  /// </remarks>
  abstract ModelAnimations: path: string -> Animation3DClips

  /// <summary>
  /// Loads and caches skeleton data (bone names + inverse-bind matrices) from
  /// a raw model file via Assimp at runtime.
  /// </summary>
  /// <remarks>
  /// Used for GPU skinning via <c>Draw3D.drawSkinnedMesh</c>. Returns
  /// <c>ValueNone</c> if the model has no bones. Same path rules as
  /// <see cref="M:Mibo.Elmish.IAssets.ModelAnimations"/>.
  /// </remarks>
  abstract AnimatedMesh: path: string -> AnimatedMesh voption

/// <summary>
/// Implementation of <see cref="T:Mibo.Elmish.IAssets"/> backed by a MonoGame
/// <c>ContentManager</c>, with dictionary-based caches per asset type.
/// </summary>
/// <param name="content">The MonoGame content manager used to load XNB assets.</param>
type AssetsService =
  new: content: ContentManager -> AssetsService
  /// <summary>The <c>ContentManager</c> this service loads from.</summary>
  member Content: ContentManager
  interface IAssets

/// Factory for <see cref="T:Mibo.Elmish.IAssets"/> implementations.
module AssetsService =
  /// <summary>Creates an asset service over the given <c>ContentManager</c>.</summary>
  val create: content: ContentManager -> IAssets
  /// <summary>
  /// Creates an asset service from a <see cref="T:Mibo.Elmish.GameContext"/>,
  /// resolving the registered <c>ContentManager</c> (registered by the host).
  /// </summary>
  val createFromContext: ctx: GameContext -> IAssets
