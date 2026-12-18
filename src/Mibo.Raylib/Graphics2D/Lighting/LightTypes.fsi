namespace Mibo.Elmish.Graphics2D.Lighting

open System.Numerics
open Raylib_cs

/// <summary>Global ambient light applied to all lit sprites.</summary>
[<NoComparison>]
[<Struct>]
type AmbientLight2D = {
  /// <summary>Base illumination color. Lower values produce darker scenes.</summary>
  Color: Color
}

/// <summary>A radial point light (torch, lamp, explosion).</summary>
[<NoComparison>]
[<Struct>]
type PointLight2D = {
  /// <summary>World-space position of the light source.</summary>
  Position: Vector2

  /// <summary>Color of the light.</summary>
  Color: Color

  /// <summary>Brightness multiplier. 1.0 = full, 0.0 = off.</summary>
  Intensity: float32

  /// <summary>Maximum distance the light reaches in world units.</summary>
  Radius: float32

  /// <summary>Falloff curve exponent. 1.0 = linear, 2.0 = quadratic.</summary>
  Falloff: float32

  /// <summary>Whether this light should cast shadows.</summary>
  CastsShadows: bool
}

/// <summary>A directional light (sun, moon) with parallel rays.</summary>
[<NoComparison>]
[<Struct>]
type DirectionalLight2D = {
  /// <summary>Normalized direction the light travels IN (not toward). E.g. (0.3, -0.7) for sun shining down-right.</summary>
  Direction: Vector2

  /// <summary>Color of the light.</summary>
  Color: Color

  /// <summary>Brightness multiplier. 1.0 = full, 0.0 = off.</summary>
  Intensity: float32

  /// <summary>Whether this light should cast shadows.</summary>
  CastsShadows: bool
}

/// <summary>A shadow-casting occluder defined as a line segment.</summary>
[<NoComparison>]
[<Struct>]
type Occluder2D = {
  /// <summary>Start point of the occluder segment in world space.</summary>
  P1: Vector2

  /// <summary>End point of the occluder segment in world space.</summary>
  P2: Vector2
}

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.Lighting.AmbientLight2D"/>.</summary>
module AmbientLight2D =
  /// <summary>Creates an ambient light with the given color.</summary>
  val create: color: Color -> AmbientLight2D

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.Lighting.DirectionalLight2D"/>.</summary>
module DirectionalLight2D =
  /// <summary>Creates a directional light. Defaults: Color=White, Intensity=1, CastsShadows=true.</summary>
  val create: direction: Vector2 -> DirectionalLight2D
  val inline withColor: v: Color -> l: DirectionalLight2D -> DirectionalLight2D

  val inline withIntensity:
    v: float32 -> l: DirectionalLight2D -> DirectionalLight2D

  val inline withCastsShadows:
    v: bool -> l: DirectionalLight2D -> DirectionalLight2D

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.Lighting.PointLight2D"/>.</summary>
module PointLight2D =
  /// <summary>Creates a point light. Defaults: Color=White, Intensity=1, Falloff=2, CastsShadows=false.</summary>
  val create: position: Vector2 * radius: float32 -> PointLight2D
  val inline withColor: v: Color -> l: PointLight2D -> PointLight2D
  val inline withIntensity: v: float32 -> l: PointLight2D -> PointLight2D
  val inline withFalloff: v: float32 -> l: PointLight2D -> PointLight2D
  val inline withCastsShadows: v: bool -> l: PointLight2D -> PointLight2D

/// <summary>Convenience builders for <see cref="T:Mibo.Elmish.Graphics2D.Lighting.Occluder2D"/>.</summary>
module Occluder2D =
  /// <summary>Creates an occluder from two endpoints.</summary>
  val create: p1: Vector2 * p2: Vector2 -> Occluder2D
