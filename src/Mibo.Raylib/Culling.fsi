namespace Mibo.Elmish

open System.Numerics
open Raylib_cs

/// <summary>
/// Describes the relationship between a frustum and a bounded volume.
/// </summary>
type ContainmentType =
  | Disjoint = 0
  | Intersects = 1
  | Contains = 2

/// <summary>
/// Represents a bounding sphere in 3D space.
/// </summary>
[<NoComparison>]
[<Struct>]
type BoundingSphere = { Center: Vector3; Radius: float32 }

/// <summary>
/// Represents a view frustum defined by six planes extracted from a View*Projection matrix.
/// </summary>
/// <remarks>
/// Each plane is stored as a <c>Vector4</c> where (x, y, z) is the normal and w is the distance
/// from the origin along the normal direction.
/// </remarks>
type Frustum =
  new: viewProjection: Matrix4x4 -> Frustum
  /// <summary>Tests whether the given <see cref="T:Mibo.Elmish.BoundingSphere"/> is contained within the frustum.</summary>
  member Contains: sphere: BoundingSphere -> ContainmentType
  /// <summary>Tests whether the given <see cref="T:Raylib_cs.BoundingBox"/> is contained within the frustum.</summary>
  member Contains: box: BoundingBox -> ContainmentType

/// <summary>
/// Generic helper functions for visibility culling.
/// </summary>
/// <remarks>
/// These helpers operate on the custom frustum/primitives to separate
/// spatial partitioning logic from rendering logic.
/// </remarks>
module Culling =
  /// <summary>Checks if a bounding sphere is within the view frustum.</summary>
  /// <remarks>Returns true if fully inside or intersecting (partially visible).</remarks>
  val inline isVisible: frustum: Frustum -> sphere: BoundingSphere -> bool
  /// <summary>Checks if an axis-aligned bounding box is within the view frustum.</summary>
  /// <remarks>Returns true if fully inside or intersecting (partially visible). Useful for culling axis-aligned geometry or spatial partition nodes.</remarks>
  val inline isVisibleBox: frustum: Frustum -> box: BoundingBox -> bool
  /// <summary>Checks if a 2D rectangle intersects with the visible camera bounds.</summary>
  /// <remarks>Use with <see cref="M:Mibo.Elmish.Camera2D.viewportBounds"/> to get the view bounds.</remarks>
  /// <example>
  /// <code>
  /// let viewBounds = Camera2D.viewportBounds &amp;camera width height
  /// if Culling.isVisible2D viewBounds sprite.Bounds then
  ///     // Render sprite
  /// </code>
  /// </example>
  val inline isVisible2D: viewBounds: Rectangle -> itemBounds: Rectangle -> bool
