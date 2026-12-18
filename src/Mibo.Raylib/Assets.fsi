namespace Mibo.Elmish

open System
open System.Collections.Generic
open System.IO
open FSharp.NativeInterop
open Raylib_cs

/// <summary>
/// Per-game asset loader/cache service for the raylib backend.
/// </summary>
/// <remarks>
/// Provides cached loading for textures, fonts, sounds, models, and shaders
/// from loose files (no content pipeline). Extends <see cref="T:Mibo.Elmish.IAssetCache"/>
/// so portable code can cache custom assets without referencing a backend.
/// </remarks>
/// <example>
/// <code>
/// let assets = GameContext.getService&lt;IAssets&gt; ctx
/// let tex = assets.Texture "sprites/player.png"
/// let font = assets.Font "fonts/main.ttf"
/// let config = assets.GetOrCreate "gameConfig" (fun () -> loadConfig())
/// </code>
/// </example>
type IAssets =
  inherit IAssetCache

  /// <summary>Loads and caches a <see cref="T:Raylib_cs.Texture2D"/> from file.</summary>
  abstract Texture: path: string -> Texture2D

  /// <summary>Loads and caches a <see cref="T:Raylib_cs.Font"/> from file.</summary>
  abstract Font: path: string -> Font

  /// <summary>Loads and caches a <see cref="T:Raylib_cs.Sound"/> from file.</summary>
  abstract Sound: path: string -> Sound

  /// <summary>Loads and caches a <see cref="T:Raylib_cs.Model"/> from file.</summary>
  abstract Model: path: string -> Model

  /// <summary>Loads and caches <see cref="T:Raylib_cs.ModelAnimation"/>[] from file.</summary>
  /// <remarks>
  /// Loads all skeletal animations from a model file (glb/gltf/iqm).
  /// Returns an empty array if the model has no animations.
  /// </remarks>
  abstract ModelAnimations: path: string -> ModelAnimation[]

/// <summary>
/// Implementation of <see cref="T:Mibo.Elmish.IAssets"/> with dictionary-based caches.
/// </summary>
/// <param name="baseAssetPath">Optional base path prepended to all relative asset paths.</param>
type AssetsService =
  new: baseAssetPath: string voption -> AssetsService
  member BasePath: string voption
  interface IAssets

/// Factory for <see cref="T:Mibo.Elmish.IAssets"/> implementations.
module AssetsService =
  /// <summary>Creates an asset service with no base path.</summary>
  val create: unit -> IAssets
  /// <summary>Creates an asset service where all relative paths are prepended with the given base path.</summary>
  val createWithBasePath: basePath: string -> IAssets
