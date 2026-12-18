namespace Mibo.Elmish.Graphics2D

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities

/// <summary>
/// Loads compiled MonoGame effect (.mgfx) files from embedded resources.
/// </summary>
/// <remarks>
/// <para>
/// The Mibo.MonoGame.fsproj embeds compiled shader variants for four backends:
/// <c>.dx.mgfx</c> (DirectX 11), <c>.dx12.mgfx</c> (DirectX 12),
/// <c>.ogl.mgfx</c> (OpenGL), and <c>.vk.mgfx</c> (Vulkan).
/// </para>
/// <para>
/// Platform detection uses <c>MonoGame.Framework.Utilities.PlatformInfo.GraphicsBackend</c>
/// to pick the appropriate variant.
/// </para>
/// <para>
/// Compiled shader bytes are cached; a new <c>Effect</c> is instantiated per
/// call so each <c>LightContext2D</c> owns and disposes its own instance.
/// </para>
/// </remarks>
module ShaderLoader =
  /// <summary>
  /// Loads a compiled MonoGame effect from an embedded .mgfx resource.
  /// </summary>
  /// <param name="gd">The graphics device to create the effect on.</param>
  /// <param name="name">Base name of the effect (e.g. <c>"LitSprite"</c> or <c>"LitSpriteNormalMap"</c>).</param>
  /// <returns>A new <see cref="Effect"/>, or <c>ValueNone</c> if the resource is missing.</returns>
  /// <remarks>Each call returns a fresh <c>Effect</c> owned by the caller; cached bytes are reused.</remarks>
  val loadEffect: gd: GraphicsDevice -> name: string -> Effect voption
