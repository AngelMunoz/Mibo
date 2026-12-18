namespace Mibo.Elmish.Graphics2D.Lighting

open System
open System.Numerics
open Microsoft.Xna.Framework
open Mibo.Layout

/// <summary>
/// Helpers for generating shadow-casting occluders from grid-based levels.
/// </summary>
module GridOccluders =

  /// <summary>
  /// Flags specifying which edges of a grid cell should generate shadow-casting occluders.
  /// </summary>
  [<Flags>]
  type Edge =
    | None = 0
    | Top = 1
    | Bottom = 2
    | Left = 4
    | Right = 8
    | All = 15

  /// <summary>
  /// Generates <see cref="Occluder2D"/> line segments for exposed edges of solid cells
  /// in a <see cref="CellGrid2D"/>, filtering to only the requested <paramref name="edges"/>.
  /// </summary>
  /// <param name="isSolid">Predicate that returns true for solid/obstacle cell contents.</param>
  /// <param name="edges">Which cell edges may produce occluders (e.g. <c>Edge.Bottom ||| Edge.Left ||| Edge.Right</c> for platformers, <c>Edge.All</c> for top-down).</param>
  /// <param name="grid">The grid to scan.</param>
  val fromCellGrid:
    isSolid: ('T -> bool) ->
    edges: Edge ->
    grid: CellGrid2D<'T> ->
      Occluder2D array
