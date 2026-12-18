namespace Mibo.Layout3D

open System.Numerics

/// A simple axis-aligned bounding box struct for volume queries.
[<NoComparison>]
[<Struct>]
type BoundingBox = { Min: Vector3; Max: Vector3 }
