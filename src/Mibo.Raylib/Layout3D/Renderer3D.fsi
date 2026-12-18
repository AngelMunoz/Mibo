namespace Mibo.Layout3D

open System.Buffers
open System.Collections.Generic
open System.Numerics
open System.Runtime.InteropServices
open Mibo.Elmish
open Mibo.Elmish.Graphics3D
open Mibo.Layout

/// <summary>
/// Contextual object for instanced cell grid rendering.
/// Bundles the key/material/transform functions and manages internal reusable
/// storage and snapshot pooling to avoid per-frame allocations.
/// </summary>
type InstancedRenderContext<'T, 'K when 'K: equality> =
  new:
    [<InlineIfLambda>] getKey: ('T -> 'K) *
    [<InlineIfLambda>] getMeshesAndMaterial:
      ('T -> struct (Raylib_cs.Mesh * Material3D) array) *
    [<InlineIfLambda>] getTransform: (Vector3 -> 'T -> Matrix4x4) ->
      InstancedRenderContext<'T, 'K>

  member internal Storage: Dictionary<'K, struct (ResizeArray<Matrix4x4> * 'T)>
  member internal SnapshotPool: ResizeArray<struct (Matrix4x4 array * int)>
  member GetKey: ('T -> 'K)

  member GetMeshesAndMaterial:
    ('T -> struct (Raylib_cs.Mesh * Material3D) array)

  member GetTransform: (Vector3 -> 'T -> Matrix4x4)

  /// <summary>Installs the rectangle transform. Internal — set by the
  /// <c>Rect</c> factory.</summary>
  member internal SetRectTransform:
    f: (CellRect -> Vector3 -> 'T -> Matrix4x4) -> unit

  member internal RectTransform:
    (CellRect -> Vector3 -> 'T -> Matrix4x4) voption

  /// <summary>Installs the per-sub-mesh shader resolver. Internal — set by the
  /// overload constructor that returns (mesh, material, shader) triples.</summary>
  member internal SetPerMeshShaderResolver:
    f:
      ('T
        -> struct (Raylib_cs.Mesh * Material3D * Raylib_cs.Shader voption) array) ->
      unit

  member internal PerMeshShaderResolver:
    ('T -> struct (Raylib_cs.Mesh * Material3D * Raylib_cs.Shader voption) array) voption

  /// <summary>
  /// Overload constructor for per-sub-mesh shaders: each triple may carry a
  /// <c>Shader voption</c>. A <c>ValueSome</c> shader wraps that sub-mesh's
  /// instanced draw in its own <c>BeginEffect</c>/<c>EndEffect</c> scope;
  /// <c>ValueNone</c> uses the default PBR instanced path. Existing
  /// two-element contexts are unaffected.
  /// </summary>
  new:
    getKey: ('T -> 'K) *
    getMeshesMaterialAndShader:
      ('T
        -> struct (Raylib_cs.Mesh * Material3D * Raylib_cs.Shader voption) array) *
    getTransform: (Vector3 -> 'T -> Matrix4x4) ->
      InstancedRenderContext<'T, 'K>

  /// <summary>
  /// Builds a context whose transform receives the rectangle each instance
  /// covers — the anchor's own cell on the cell-walk members, the anchor's
  /// rectangle on the occupancy members — so one model scales to the cells it
  /// stands for:
  /// <c>InstancedRenderContext&lt;Cell, string&gt;.Rect(getKey, getMeshesAndMaterial, getTransform)</c>.
  /// </summary>
  static member Rect:
    getKey: ('T -> 'K) *
    getMeshesAndMaterial: ('T -> struct (Raylib_cs.Mesh * Material3D) array) *
    getTransform: (CellRect -> Vector3 -> 'T -> Matrix4x4) ->
      InstancedRenderContext<'T, 'K>

  /// <summary>
  /// Returns pooled snapshot arrays to <see cref="T:System.Buffers.ArrayPool`1"/>
  /// and clears internal tracking state. Call once per frame <b>before</b>
  /// invoking <c>renderInstanced</c> or <c>renderVolumeInstanced</c>.
  /// </summary>
  /// <remarks>
  /// Skippable if GC pressure from instanced rendering is acceptable,
  /// but recommended for steady-state zero-alloc rendering.
  /// </remarks>
  member ResetFrameBuffers: unit -> unit
  /// <summary>
  /// Fills the context from every populated cell of a 2D footprint grid —
  /// square or hex — and emits the instanced draws, one per key. This is
  /// the heightmap replacement for the retired whole-volume renderers. Each
  /// cell is its own instance, so a cell that covers several cells draws at
  /// one cell; use the occupancy member for those.
  /// </summary>
  member RenderInstanced: buffer: RenderBuffer3D * grid: CellGrid2D<'T> -> unit

  /// <summary>
  /// <c>RenderInstanced</c> over the anchors of an occupancy: one instance per
  /// anchor, and each anchor's rectangle reaches the transform. A covered cell
  /// draws nothing of its own, so a plate stays one instance.
  /// </summary>
  member RenderInstanced:
    buffer: RenderBuffer3D * grid: CellGrid2D<'T> * occupancy: Occupancy -> unit

  /// <summary>
  /// Like <c>RenderInstanced</c> but restricted to a world-space window
  /// (left/top/right/bottom in <c>int</c> world coordinates). Hex grids
  /// cull with an orientation-aware window. A cell-windowed walk drops a
  /// large instance once its anchor leaves the window: use the occupancy
  /// member for a map with spans.
  /// </summary>
  member RenderWindowInstanced:
    buffer: RenderBuffer3D *
    left: int *
    top: int *
    right: int *
    bottom: int *
    grid: CellGrid2D<'T> ->
      unit

  /// <summary>
  /// <c>RenderWindowInstanced</c> over the anchors of an occupancy: the
  /// world-space window becomes a cell range, and every anchor whose rectangle
  /// intersects it is drawn — so an instance that covers a window cell from an
  /// anchor outside the window stays drawn.
  /// </summary>
  member RenderWindowInstanced:
    buffer: RenderBuffer3D *
    left: int *
    top: int *
    right: int *
    bottom: int *
    grid: CellGrid2D<'T> *
    occupancy: Occupancy ->
      unit

  /// <summary>
  /// <c>RenderInstanced</c> wrapping each key's draws in a
  /// <c>BeginEffect</c>/<c>EndEffect</c> scope when
  /// <paramref name="shaderForKey"/> returns <c>ValueSome</c>.
  /// </summary>
  member RenderInstancedWithEffect:
    buffer: RenderBuffer3D *
    grid: CellGrid2D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>
  /// <c>RenderInstanced</c> with an occupancy and per-key effect scoping, like
  /// <c>RenderInstancedWithEffect</c>.
  /// </summary>
  member RenderInstancedWithEffect:
    buffer: RenderBuffer3D *
    grid: CellGrid2D<'T> *
    occupancy: Occupancy *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>
  /// <c>RenderWindowInstanced</c> with per-key effect scoping, like
  /// <c>RenderInstancedWithEffect</c>.
  /// </summary>
  member RenderWindowInstancedWithEffect:
    buffer: RenderBuffer3D *
    left: int *
    top: int *
    right: int *
    bottom: int *
    grid: CellGrid2D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>
  /// <c>RenderWindowInstanced</c> with an occupancy and per-key effect
  /// scoping.
  /// </summary>
  member RenderWindowInstancedWithEffect:
    buffer: RenderBuffer3D *
    left: int *
    top: int *
    right: int *
    bottom: int *
    grid: CellGrid2D<'T> *
    occupancy: Occupancy *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  member internal EmitInstanced: buffer: RenderBuffer3D -> unit

  /// <summary>
  /// Emits instanced draws with one <c>BeginEffect</c>/<c>EndEffect</c> scope per grid
  /// key when <paramref name="shaderForKey"/> returns <c>ValueSome</c>. <c>ValueNone</c>
  /// falls through to the default PBR instanced path for that key. Ignores any
  /// per-sub-mesh resolver to avoid nesting effect scopes.
  /// </summary>
  member internal EmitInstancedWithEffect:
    buffer: RenderBuffer3D * shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

[<System.Obsolete("Author 3D as a 2D grid with per-column height; render from your own instance data")>]
module CellGridRenderer3D =
  val inline render:
    grid: CellGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (Vector3 -> 'T -> unit) ->
      unit

  val inline renderVolume:
    bounds: BoundingBox ->
    grid: CellGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (Vector3 -> 'T -> unit) ->
      unit

  val inline renderWithIndices:
    grid: CellGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (int -> int -> int -> Vector3 -> 'T -> unit) ->
      unit

  /// <summary>
  /// Renders a cell grid using GPU instancing. Cells are grouped by a key function,
  /// and each group emits one <c>DrawMeshInstanced</c> per sub-mesh.
  /// </summary>
  val renderInstanced:
    ctx: InstancedRenderContext<'T, 'K> ->
    grid: CellGrid3D<'T> ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderInstanced</c> but restricted to a bounding volume.
  /// </summary>
  val renderVolumeInstanced:
    ctx: InstancedRenderContext<'T, 'K> ->
    bounds: BoundingBox ->
    grid: CellGrid3D<'T> ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderInstanced</c> but wraps each key's draws in a
  /// <c>BeginEffect</c>/<c>EndEffect</c> scope when <paramref name="shaderForKey"/>
  /// returns <c>ValueSome</c>. A <c>ValueNone</c> key uses the default PBR path.
  /// Whole-grid shading: pass <c>fun _ -> ValueSome shader</c>.
  /// </summary>
  val renderInstancedWithEffect:
    ctx: InstancedRenderContext<'T, 'K> ->
    grid: CellGrid3D<'T> ->
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderVolumeInstanced</c> but wraps each key's draws in a
  /// <c>BeginEffect</c>/<c>EndEffect</c> scope when <paramref name="shaderForKey"/>
  /// returns <c>ValueSome</c>.
  /// </summary>
  val renderVolumeInstancedWithEffect:
    ctx: InstancedRenderContext<'T, 'K> ->
    bounds: BoundingBox ->
    grid: CellGrid3D<'T> ->
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

[<System.Obsolete("Author 3D as a 2D grid with per-column height; render from your own instance data")>]
module HexGrid3DRenderer =
  val inline render:
    grid: HexGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (Vector3 -> 'T -> unit) ->
      unit

  val inline renderVolume:
    bounds: BoundingBox ->
    grid: HexGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (Vector3 -> 'T -> unit) ->
      unit

  val inline renderWithIndices:
    grid: HexGrid3D<'T> ->
    [<InlineIfLambda>] renderCell: (int -> int -> int -> Vector3 -> 'T -> unit) ->
      unit

  /// <summary>
  /// Renders a hex grid using GPU instancing. Cells are grouped by a key function,
  /// and each group emits one <c>DrawMeshInstanced</c> per sub-mesh.
  /// </summary>
  val renderInstanced:
    ctx: InstancedRenderContext<'T, 'K> ->
    grid: HexGrid3D<'T> ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderInstanced</c> but restricted to a bounding volume.
  /// </summary>
  val renderVolumeInstanced:
    ctx: InstancedRenderContext<'T, 'K> ->
    bounds: BoundingBox ->
    grid: HexGrid3D<'T> ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderInstanced</c> but wraps each key's draws in a
  /// <c>BeginEffect</c>/<c>EndEffect</c> scope when <paramref name="shaderForKey"/>
  /// returns <c>ValueSome</c>. A <c>ValueNone</c> key uses the default PBR path.
  /// Whole-grid shading: pass <c>fun _ -> ValueSome shader</c>.
  /// </summary>
  val renderInstancedWithEffect:
    ctx: InstancedRenderContext<'T, 'K> ->
    grid: HexGrid3D<'T> ->
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

  /// <summary>
  /// Like <c>renderVolumeInstanced</c> but wraps each key's draws in a
  /// <c>BeginEffect</c>/<c>EndEffect</c> scope when <paramref name="shaderForKey"/>
  /// returns <c>ValueSome</c>.
  /// </summary>
  val renderVolumeInstancedWithEffect:
    ctx: InstancedRenderContext<'T, 'K> ->
    bounds: BoundingBox ->
    grid: HexGrid3D<'T> ->
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
    buffer: RenderBuffer3D ->
      unit
      when 'K: equality

type InstancedRenderContext<'T, 'K when 'K: equality> with
  /// <summary>Emit instanced draw commands for every occupied cell of <paramref name="grid"/>,
  /// shaded by the default PBR instanced path.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderCellGridInstanced:
    buffer: RenderBuffer3D * grid: CellGrid3D<'T> -> unit

  /// <summary>Emit instanced draw commands for every occupied cell of <paramref name="grid"/>,
  /// grouping cells by <paramref name="shaderForKey"/>: cells whose key maps to a shader are
  /// shaded by it (when it opts into instancing), keys mapped to ValueNone keep the default PBR
  /// instanced path. See docs/graphics3d/instancing.md.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderCellGridInstanced:
    buffer: RenderBuffer3D *
    grid: CellGrid3D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>Emit instanced draw commands for the occupied cells of <paramref name="grid"/>
  /// inside <paramref name="bounds"/>, shaded by the default PBR instanced path.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderCellGridVolumeInstanced:
    buffer: RenderBuffer3D * bounds: BoundingBox * grid: CellGrid3D<'T> -> unit

  /// <summary>Emit instanced draw commands for the occupied cells of <paramref name="grid"/>
  /// inside <paramref name="bounds"/>, grouping cells by <paramref name="shaderForKey"/>:
  /// cells whose key maps to a shader are shaded by it (when it opts into instancing), keys
  /// mapped to ValueNone keep the default PBR instanced path. See docs/graphics3d/instancing.md.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderCellGridVolumeInstanced:
    buffer: RenderBuffer3D *
    bounds: BoundingBox *
    grid: CellGrid3D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>Emit instanced draw commands for every occupied cell of the hex
  /// <paramref name="grid"/>, shaded by the default PBR instanced path.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderHexGridInstanced:
    buffer: RenderBuffer3D * grid: HexGrid3D<'T> -> unit

  /// <summary>Emit instanced draw commands for every occupied cell of the hex
  /// <paramref name="grid"/>, grouping cells by <paramref name="shaderForKey"/>: cells whose key
  /// maps to a shader are shaded by it (when it opts into instancing), keys mapped to ValueNone
  /// keep the default PBR instanced path. See docs/graphics3d/instancing.md.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderHexGridInstanced:
    buffer: RenderBuffer3D *
    grid: HexGrid3D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit

  /// <summary>Emit instanced draw commands for the occupied cells of the hex
  /// <paramref name="grid"/> inside <paramref name="bounds"/>, shaded by the default PBR
  /// instanced path.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderHexGridVolumeInstanced:
    buffer: RenderBuffer3D * bounds: BoundingBox * grid: HexGrid3D<'T> -> unit

  /// <summary>Emit instanced draw commands for the occupied cells of the hex
  /// <paramref name="grid"/> inside <paramref name="bounds"/>, grouping cells by
  /// <paramref name="shaderForKey"/>: cells whose key maps to a shader are shaded by it (when
  /// it opts into instancing), keys mapped to ValueNone keep the default PBR instanced path.
  /// See docs/graphics3d/instancing.md.</summary>
  [<System.Obsolete("Render a CellGrid2D footprint grid instead: RenderInstanced and RenderWindowInstanced")>]
  member RenderHexGridVolumeInstanced:
    buffer: RenderBuffer3D *
    bounds: BoundingBox *
    grid: HexGrid3D<'T> *
    shaderForKey: ('K -> Raylib_cs.Shader voption) ->
      unit
