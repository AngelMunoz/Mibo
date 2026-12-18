namespace Mibo.Layout

open System.Collections.Generic
open System.Numerics

[<System.Obsolete("A layered grid is a dictionary of grids; own the dictionary in game code")>]
type LayeredHexGrid<'T> = {
  Width: int
  Height: int
  Size: float32
  Origin: Vector2
  Orientation: HexOrientation
  Layers: Dictionary<int, HexGrid<'T>>
}

[<System.Obsolete("A layered grid is a dictionary of grids; own the dictionary in game code")>]
module LayeredHexGrid =
  val create:
    width: int ->
    height: int ->
    size: float32 ->
    origin: Vector2 ->
    orientation: HexOrientation ->
      LayeredHexGrid<'T>

  val getOrAddLayer:
    index: int ->
    grid: LayeredHexGrid<'T> ->
      struct (HexGrid<'T> * LayeredHexGrid<'T>)

[<System.Obsolete("A layered grid is a dictionary of grids; own the dictionary in game code")>]
module LayeredHexLayout =
  val inline layer:
    index: int ->
    [<InlineIfLambda>] f: (HexGridSection<'T> -> HexGridSection<'T>) ->
    grid: LayeredHexGrid<'T> ->
      LayeredHexGrid<'T>
