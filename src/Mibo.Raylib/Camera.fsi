namespace Mibo.Elmish

open System
open System.Numerics
open Raylib_cs

/// <summary>
/// Camera rendering configuration for 2D multi-camera support.
/// </summary>
/// <remarks>
/// <para>
/// Controls how a camera renders: viewport bounds and clear behavior.
/// Construct via <see cref="M:Mibo.Elmish.Camera2D.render"/> and the <c>with*</c> modifiers.
/// </para>
/// <para>
/// <c>ClearColor</c> doubles as the clear signal:
/// <c>ValueNone</c> = don't clear (overlay on existing content),
/// <c>ValueSome color</c> = clear with this color before rendering.
/// </para>
/// </remarks>
[<NoComparison>]
[<Struct>]
type Camera2DConfig = {
  /// <summary>The raylib 2D camera for rendering.</summary>
  Camera: Raylib_cs.Camera2D
  /// <summary>Viewport in normalized screen coordinates (0-1). ValueNone = fullscreen.</summary>
  Viewport: Raylib_cs.Rectangle voption
  /// <summary>Clear color before rendering. ValueNone = don't clear. ValueSome = clear with this color.</summary>
  ClearColor: Color voption
}

/// <summary>
/// Helper functions for 2D Cameras (Orthographic projection).
/// </summary>
/// <remarks>
/// <para>Use these for top-down, side-scrolling, or any 2D game rendering.</para>
/// <para>
/// The raylib <c>Camera2D</c> is a native mutable struct. The read-only helpers
/// (<c>viewportBounds</c>/<c>screenToWorld</c>/<c>worldToScreen</c>) take it by <c>inref</c>
/// (no copy, use <c>&amp;camera</c> at the call site), the movement helpers
/// (<c>smoothFollow</c>/<c>clampTarget</c>) take it by <c>byref</c> and mutate it in place,
/// and the config builders take it by value (the camera is stored in the config regardless).
/// </para>
/// </remarks>
module Camera2D =
  /// <summary>Calculates the visible world bounds for a raylib Camera2D.</summary>
  /// <param name="camera">Passed by read-only reference (<c>&amp;camera</c>) to avoid copying the native struct.</param>
  val inline viewportBounds:
    camera: inref<Camera2D> -> width: float32 -> height: float32 -> Rectangle

  /// <summary>
  /// Creates a raylib <c>Camera2D</c> centered on the given position.
  /// </summary>
  val inline create:
    position: Vector2 -> zoom: float32 -> viewportSize: Vector2 -> Camera2D

  /// <summary>Converts a screen position (pixels) to world position.</summary>
  /// <param name="camera">Passed by read-only reference (<c>&amp;camera</c>) to avoid copying the native struct.</param>
  val inline screenToWorld:
    camera: inref<Camera2D> -> screenPos: Vector2 -> Vector2

  /// <summary>Converts a world position to screen position (pixels).</summary>
  /// <param name="camera">Passed by read-only reference (<c>&amp;camera</c>) to avoid copying the native struct.</param>
  val inline worldToScreen:
    camera: inref<Camera2D> -> worldPos: Vector2 -> Vector2

  /// <summary>
  /// Smoothly interpolate the camera target toward a world position.
  /// </summary>
  /// <param name="camera">Passed by reference (<c>&amp;camera</c>) so mutations are visible to the caller.</param>
  val inline smoothFollow:
    camera: byref<Camera2D> -> target: Vector2 -> speed: float32 -> unit

  /// <summary>
  /// Clamp the camera target to a world bounds rectangle.
  /// </summary>
  /// <param name="camera">Passed by reference (<c>&amp;camera</c>) so mutations are visible to the caller.</param>
  val inline clampTarget:
    camera: byref<Camera2D> ->
    minX: float32 ->
    minY: float32 ->
    maxX: float32 ->
    maxY: float32 ->
      unit

  /// <summary>
  /// Create a rendering config from a 2D camera.
  /// Defaults: fullscreen, no clear.
  /// </summary>
  val inline render: camera: Camera2D -> Camera2DConfig

  /// <summary>Set viewport in normalized screen coordinates (0-1).</summary>
  val inline withViewport:
    viewport: Rectangle -> config: Camera2DConfig -> Camera2DConfig

  /// <summary>Clear with this color before rendering.</summary>
  val inline withClear: color: Color -> config: Camera2DConfig -> Camera2DConfig

  /// <summary>Split-screen left half. Clears with given color.</summary>
  val inline splitScreenLeft:
    camera: Camera2D -> clearColor: Color -> Camera2DConfig

  /// <summary>Split-screen right half. Clears with given color.</summary>
  val inline splitScreenRight:
    camera: Camera2D -> clearColor: Color -> Camera2DConfig

  /// <summary>Split-screen top half. Clears with given color.</summary>
  val inline splitScreenTop:
    camera: Camera2D -> clearColor: Color -> Camera2DConfig

  /// <summary>Split-screen bottom half. Clears with given color.</summary>
  val inline splitScreenBottom:
    camera: Camera2D -> clearColor: Color -> Camera2DConfig

/// <summary>
/// Camera rendering configuration for 3D pipelines.
/// </summary>
/// <remarks>
/// <para>
/// Controls how a camera renders: viewport bounds and clear behavior.
/// Construct via <see cref="M:Mibo.Elmish.Camera3D.render"/> and the <c>with*</c> modifiers.
/// </para>
/// <para>
/// <c>ClearColor</c> doubles as the clear signal:
/// <c>ValueNone</c> = don't clear (overlay on existing content),
/// <c>ValueSome color</c> = clear with this color before rendering.
/// </para>
/// </remarks>
[<NoComparison>]
[<Struct>]
type Camera3DConfig = {
  /// <summary>The raylib camera for rendering.</summary>
  Camera: Raylib_cs.Camera3D
  /// <summary>Viewport in normalized screen coordinates (0-1). ValueNone = fullscreen.</summary>
  Viewport: Raylib_cs.Rectangle voption
  /// <summary>Clear color before rendering. ValueNone = don't clear. ValueSome = clear with this color.</summary>
  ClearColor: Color voption
}

/// <summary>
/// Helper functions for 3D Cameras (Perspective / Orthographic projection).
/// </summary>
/// <remarks>
/// <para>
/// Use these for first-person, third-person, or any 3D game rendering.
/// </para>
/// <para>
/// The raylib <c>Camera3D</c> is a native mutable struct. <c>screenPointToRay</c> takes it
/// by <c>inref</c> (use <c>&amp;camera</c>); the config builders take it by value; the
/// constructors (<c>create</c>/<c>orbit</c>) and modifiers (<c>withUp</c>/<c>asOrthographic</c>)
/// return a new <c>Camera3D</c>.
/// </para>
/// </remarks>
module Camera3D =
  /// <summary>
  /// Creates a perspective <c>Camera3D</c> that looks at a target from a position.
  /// </summary>
  /// <remarks>
  /// Mirrors the MonoGame <c>Camera3D.create</c> capability, but returns the native
  /// raylib <c>Camera3D</c> struct. The field-of-view is in **degrees** (raylib convention),
  /// unlike MonoGame's radians. Near/far planes and aspect ratio are managed internally
  /// by raylib's <c>BeginMode3D</c>, so they are not parameters here.
  /// Up defaults to <c>Vector3.UnitY</c>; override with <see cref="M:Mibo.Elmish.Camera3D.withUp"/>.
  /// </remarks>
  /// <param name="position">Camera position in world space.</param>
  /// <param name="target">Point the camera is looking at.</param>
  /// <param name="fovy">Vertical field of view in **degrees**.</param>
  val inline create:
    position: Vector3 -> target: Vector3 -> fovy: float32 -> Camera3D

  /// <summary>
  /// Creates an orbiting perspective <c>Camera3D</c> using spherical coordinates.
  /// </summary>
  /// <remarks>
  /// Useful for third-person cameras, inspection views, or editor cameras.
  /// The field-of-view is in **degrees** (raylib convention).
  /// </remarks>
  /// <param name="target">Point the camera orbits around.</param>
  /// <param name="yaw">Horizontal rotation angle in radians.</param>
  /// <param name="pitch">Vertical rotation angle in radians.</param>
  /// <param name="radius">Distance from target.</param>
  /// <param name="fovy">Vertical field of view in **degrees**.</param>
  val inline orbit:
    target: Vector3 ->
    yaw: float32 ->
    pitch: float32 ->
    radius: float32 ->
    fovy: float32 ->
      Camera3D

  /// <summary>Set the up vector (default is <c>Vector3.UnitY</c>).</summary>
  val inline withUp: up: Vector3 -> camera: Camera3D -> Camera3D
  /// <summary>
  /// Switch the camera to orthographic projection.
  /// </summary>
  /// <remarks>
  /// <c>FovY</c> is reinterpreted as the vertical view size in world units.
  /// </remarks>
  val inline asOrthographic: camera: Camera3D -> Camera3D

  /// <summary>
  /// Creates a ray from screen coordinates for mouse/touch picking.
  /// </summary>
  /// <remarks>
  /// Thin wrapper over raylib's native <c>Raylib.GetScreenToWorldRay</c>, returning the native
  /// <c>Raylib_cs.Ray</c> so it composes with raylib's own picking/collision helpers.
  /// Mirrors the MonoGame <c>Camera3D.screenPointToRay</c> capability.
  /// </remarks>
  /// <param name="camera">Passed by read-only reference (<c>&amp;camera</c>) to avoid copying the native struct.</param>
  /// <param name="screenPos">The screen position in pixels.</param>
  val inline screenPointToRay:
    camera: inref<Camera3D> -> screenPos: Vector2 -> Ray

  /// <summary>
  /// Create a rendering config from a raylib camera.
  /// Defaults: fullscreen, no clear.
  /// </summary>
  val inline render: camera: Camera3D -> Camera3DConfig

  /// <summary>Set viewport in normalized screen coordinates (0-1).</summary>
  val inline withViewport:
    viewport: Rectangle -> config: Camera3DConfig -> Camera3DConfig

  /// <summary>Clear with this color before rendering.</summary>
  val inline withClear: color: Color -> config: Camera3DConfig -> Camera3DConfig

  /// <summary>Split-screen left half. Clears with given color.</summary>
  val inline splitScreenLeft:
    camera: Camera3D -> clearColor: Color -> Camera3DConfig

  /// <summary>Split-screen right half. Clears with given color.</summary>
  val inline splitScreenRight:
    camera: Camera3D -> clearColor: Color -> Camera3DConfig

  /// <summary>Split-screen top half. Clears with given color.</summary>
  val inline splitScreenTop:
    camera: Camera3D -> clearColor: Color -> Camera3DConfig

  /// <summary>Split-screen bottom half. Clears with given color.</summary>
  val inline splitScreenBottom:
    camera: Camera3D -> clearColor: Color -> Camera3DConfig
