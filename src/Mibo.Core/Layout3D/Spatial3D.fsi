namespace Mibo.Layout3D

open System
open System.Buffers
open System.Numerics
open Mibo.Layout

[<System.Obsolete("Query the 2D footprint with Grid2DSpatial or Hex2DSpatial")>]
module Grid3DSpatial =
  val inline internal toIndex< ^a, ^b, ^c, ^d, ^e, ^f, ^g, ^h, ^i, 'j
    when (^a or ^b): (static member (+): ^a * ^b -> ^i)
    and (^c or ^d): (static member (*): ^c * ^d -> ^b)
    and (^e or ^d): (static member (*): ^e * ^d -> ^f)
    and (^f or ^g): (static member (*): ^f * ^g -> ^h)
    and (^i or ^h): (static member (+): ^i * ^h -> 'j)> :
    x: ^a -> y: ^c -> z: ^e -> w: ^d -> h: ^g -> 'j

  /// Internal helpers for A* pathfinding. Not intended for direct use.
  module Internal =
    [<Struct>]
    type AStarNode = {
      X: int
      Y: int
      Z: int
      Priority: float32
    }

    /// Min-heap priority queue for 3D A* pathfinding over a pooled backing array.
    [<Struct>]
    type MinHeap = {
      mutable Items: AStarNode[]
      mutable Count: int
    }

    val inline internal create: capacity: int -> MinHeap
    val inline internal count: heap: MinHeap -> int
    val inline internal push: heap: byref<MinHeap> -> node: AStarNode -> unit
    val inline internal tryPop: heap: byref<MinHeap> -> AStarNode voption
    val inline internal dispose: heap: byref<MinHeap> -> unit

  /// Returns the 6 face-adjacent neighbors of (x, y, z).
  val inline neighbors6:
    x: int ->
    y: int ->
    z: int ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array

  /// Returns the 26 surrounding neighbors (face + edge + corner).
  val inline neighbors26:
    x: int32 ->
    y: int32 ->
    z: int32 ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array

  /// Manhattan distance in 3D.
  val inline distanceManhattan< ^a, ^b, ^c, ^d, ^e, ^f, ^g, ^h, ^i, ^j
    when (^b or ^a): (static member (-): ^b * ^a -> ^c)
    and (^c or ^d): (static member (+): ^c * ^d -> ^g)
    and ^c: (static member Abs: ^c -> ^c)
    and ^d: (static member Abs: ^d -> ^d)
    and (^e or ^f): (static member (-): ^e * ^f -> ^d)
    and (^g or ^h): (static member (+): ^g * ^h -> int)
    and ^h: (static member Abs: ^h -> ^h)
    and (^i or ^j): (static member (-): ^i * ^j -> ^h)> :
    x1: ^a -> y1: ^f -> z1: ^j -> x2: ^b -> y2: ^e -> z2: ^i -> int

  /// Chebyshev distance in 3D (diagonal = 1).
  val inline distanceChebyshev< ^a, ^b, ^c, ^d, ^e, ^f
    when (^b or ^a): (static member (-): ^b * ^a -> int)
    and (^d or ^c): (static member (-): ^d * ^c -> int)
    and (^f or ^e): (static member (-): ^f * ^e -> int)> :
    x1: ^a -> y1: ^c -> z1: ^e -> x2: ^b -> y2: ^d -> z2: ^f -> int

  /// Euclidean distance in 3D.
  val inline distanceEuclidean< ^a, ^b, ^c, ^d, ^e, ^f, ^g, ^h, ^i
    when (^b or ^a): (static member (-): ^b * ^a -> ^c)
    and ^c: (static member op_Explicit: ^c -> float32)
    and (^e or ^d): (static member (-): ^e * ^d -> ^f)
    and ^f: (static member op_Explicit: ^f -> float32)
    and (^h or ^g): (static member (-): ^h * ^g -> ^i)
    and ^i: (static member op_Explicit: ^i -> float32)> :
    x1: ^a -> y1: ^d -> z1: ^g -> x2: ^b -> y2: ^e -> z2: ^h -> float32

  /// Converts a world position to the grid cell that contains it. Returns ValueNone
  /// if the position is outside the grid.
  val inline worldToCell:
    worldPos: Vector3 ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) voption

  /// Returns all cells within Chebyshev distance `range` of (x, y, z).
  val inline inRange:
    x: int32 ->
    y: int32 ->
    z: int32 ->
    range: int ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array

  /// Returns true if a 3D line from (x1,y1,z1) to (x2,y2,z2) is clear of
  /// blocked cells. Uses 3D Bresenham. Start not checked; goal IS checked.
  val inline lineOfSight:
    x1: int ->
    y1: int ->
    z1: int ->
    x2: int ->
    y2: int ->
    z2: int ->
    [<InlineIfLambda>] isBlocked: (int -> int -> int -> bool) ->
    grid: CellGrid3D<'T> ->
      bool

  /// Returns the visible cells along a 3D line from (x1,y1,z1) toward
  /// (x2,y2,z2), stopping at the first blocked cell.
  val inline lineOfSightCells:
    x1: int ->
    y1: int ->
    z1: int ->
    x2: int ->
    y2: int ->
    z2: int ->
    [<InlineIfLambda>] isBlocked: (int -> int -> int -> bool) ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array

  /// Flood fill from (x, y, z) using BFS over 6-connected neighbors.
  val inline floodFill:
    x: int ->
    y: int ->
    z: int ->
    [<InlineIfLambda>] predicate: (int -> int -> int -> bool) ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array

  /// A* pathfinding on a 3D voxel grid. Returns the shortest path as an
  /// array of coordinates, or ValueNone if no path exists.
  val inline findPath:
    startX: int ->
    startY: int ->
    startZ: int ->
    goalX: int ->
    goalY: int ->
    goalZ: int ->
    [<InlineIfLambda>] isPassable: (int -> int -> int -> bool) ->
    [<InlineIfLambda>] costFn:
      (int -> int -> int -> int -> int -> int -> float32) ->
    grid: CellGrid3D<'T> ->
      struct (int * int * int) array voption

[<System.Obsolete("Query the 2D footprint with Grid2DSpatial or Hex2DSpatial")>]
module Hex3DSpatial =
  val inline internal toIndex< ^a, ^b, ^c, ^d, ^e, ^f, ^g, ^h, ^i, 'j
    when (^a or ^b): (static member (+): ^a * ^b -> ^i)
    and (^c or ^d): (static member (*): ^c * ^d -> ^b)
    and (^e or ^d): (static member (*): ^e * ^d -> ^f)
    and (^f or ^g): (static member (*): ^f * ^g -> ^h)
    and (^i or ^h): (static member (+): ^i * ^h -> 'j)> :
    col: ^a -> row: ^c -> layer: ^e -> w: ^d -> d: ^g -> 'j

  /// Returns the 8 neighbors of a hex cell in 3D: 6 hex neighbors on the
  /// same layer plus the cells directly above and below.
  val inline neighbors:
    col: int ->
    row: int ->
    layer: int ->
    grid: HexGrid3D<'T> ->
      struct (int * int * int) array

  /// Returns only the 6 hex neighbors on the same layer.
  val inline neighborsHex:
    col: int ->
    row: int ->
    layer: int ->
    grid: HexGrid3D<'T> ->
      struct (int * int * int) array

  /// Hex distance in 3D: hex distance on the plane + layer difference.
  val inline distance< ^a, ^b, 'T
    when (^b or ^a): (static member (-): ^b * ^a -> int)> :
    c1: int ->
    r1: int ->
    l1: ^a ->
    c2: int ->
    r2: int ->
    l2: ^b ->
    grid: HexGrid3D<'T> ->
      int

  /// Converts a 3D world position to the nearest hex3D cell.
  /// The hex (XZ) plane resolves to the nearest hex center; the Y axis resolves
  /// to the containing layer.
  val inline worldToCell:
    worldPos: Vector3 -> grid: HexGrid3D<'T> -> struct (int * int * int) voption

  /// Returns all hex3D cells within `range` steps (hex + vertical).
  val inline inRange:
    col: int ->
    row: int ->
    layer: int32 ->
    range: int ->
    grid: HexGrid3D<'T> ->
      struct (int * int * int) array

  /// Returns true if a hex3D line is clear of blocked cells.
  val inline lineOfSight:
    c1: int ->
    r1: int ->
    l1: int ->
    c2: int ->
    r2: int ->
    l2: int ->
    [<InlineIfLambda>] isBlocked: (int -> int -> int -> bool) ->
    grid: HexGrid3D<'T> ->
      bool

  /// Flood fill from (col, row, layer) using BFS over hex3D neighbors.
  val inline floodFill:
    col: int ->
    row: int ->
    layer: int ->
    [<InlineIfLambda>] predicate: (int -> int -> int -> bool) ->
    grid: HexGrid3D<'T> ->
      struct (int * int * int) array

  /// A* pathfinding on a hex3D grid. Returns the shortest path or ValueNone.
  val inline findPath:
    startCol: int ->
    startRow: int ->
    startLayer: int ->
    goalCol: int ->
    goalRow: int ->
    goalLayer: int ->
    [<InlineIfLambda>] isPassable: (int -> int -> int -> bool) ->
    [<InlineIfLambda>] costFn:
      (int -> int -> int -> int -> int -> int -> float32) ->
    grid: HexGrid3D<'T> ->
      struct (int * int * int) array voption
