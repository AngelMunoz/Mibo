namespace Mibo.Layout3D

open System.Buffers
open System.Collections.Generic
open System.Runtime.InteropServices
open Microsoft.Xna.Framework
open Mibo.Elmish
open Mibo.Elmish.Graphics3D
open Mibo.Layout
open Mibo.Layout3D

/// <summary>
/// Contextual object for instanced cell-grid rendering on the MonoGame backend.
/// Bundles the key/material/transform functions and manages internal reusable
/// storage and snapshot pooling to avoid per-frame allocations.
/// </summary>
/// <remarks>
/// Ported from <c>Mibo.Raylib/Layout3D/Renderer3D.fs</c> with type swaps per §5/§6.2:
/// <list>
/// <item><c>Raylib_cs.Mesh</c> → <see cref="T:Mibo.Elmish.Graphics3D.PrimitiveMesh"/></item>
/// <item><c>System.Numerics.Matrix4x4</c> → <see cref="T:Microsoft.Xna.Framework.Matrix"/>
/// (converted at the Core↔backend boundary via <c>Conversions</c>).</item>
/// <item><c>System.Numerics.Vector3</c> → <see cref="T:Microsoft.Xna.Framework.Vector3"/> (same).</item>
/// </list>
/// The layout logic itself lives in <c>Mibo.Core.Layout3D</c> (backend-agnostic) and is
/// reused unchanged; only the renderer glue is ported.
/// </remarks>
type InstancedRenderContext<'T, 'K when 'K: equality> =
  new:
    [<InlineIfLambda>] getKey: ('T -> 'K) *
    [<InlineIfLambda>] getMeshesAndMaterial:
      ('T -> struct (PrimitiveMesh * Material3D) array) *
    [<InlineIfLambda>] getTransform: (Vector3 -> 'T -> Matrix) ->
      InstancedRenderContext<'T, 'K>

  member internal Storage: Dictionary<'K, struct (ResizeArray<Matrix> * 'T)>
  member internal SnapshotPool: ResizeArray<struct (Matrix array * int)>
  member GetKey: ('T -> 'K)
  member GetMeshesAndMaterial: ('T -> struct (PrimitiveMesh * Material3D) array)
  member GetTransform: (Vector3 -> 'T -> Matrix)

  /// <summary>Installs the rectangle transform. Internal — set by the
  /// <c>Rect</c> factory.</summary>
  member internal SetRectTransform:
    f: (CellRect -> Vector3 -> 'T -> Matrix) -> unit

  member internal RectTransform: (CellRect -> Vector3 -> 'T -> Matrix) voption

  /// <summary>Installs the per-sub-mesh shader resolver. Internal — set by the
  /// overload constructor that returns (mesh, material, shader) triples.</summary>
  member internal SetPerMeshShaderResolver:
    f:
      ('T -> struct (PrimitiveMesh * Material3D * Graphics.Effect voption) array) ->
      unit

  member internal PerMeshShaderResolver:
    ('T -> struct (PrimitiveMesh * Material3D * Graphics.Effect voption) array) voption

  member internal SetPartsResolver: f: ('T -> ModelPart array) -> unit
  member internal PartsResolver: ('T -> ModelPart array) voption

  /// <summary>
  /// Overload constructor for per-sub-mesh shaders: each triple may carry an
  /// <c>Effect voption</c>. A <c>ValueSome</c> effect wraps that sub-mesh's
  /// instanced draw in its own <c>BeginEffect</c>/<c>EndEffect</c> scope;
  /// <c>ValueNone</c> uses the default PBR instanced path. Existing
  /// two-element contexts are unaffected.
  /// </summary>
  new:
    getKey: ('T -> 'K) *
    getMeshesMaterialAndShader:
      ('T -> struct (PrimitiveMesh * Material3D * Graphics.Effect voption) array) *
    getTransform: (Vector3 -> 'T -> Matrix) ->
      InstancedRenderContext<'T, 'K>

  /// <summary>
  /// Constructs a context over zero-copy <see cref="T:Mibo.Elmish.Graphics3D.ModelPart"/> slices
  /// (e.g. <see cref="M:Mibo.Elmish.Graphics3D.ModelParts.ofModel"/> results): each group emits one
  /// instanced command per part, folding the part's own absolute bone into a pooled
  /// per-part snapshot and passing the part's real buffer offsets. The
  /// <paramref name="getTransform"/> bone fold of the two-element ctor must NOT be
  /// used here — the context applies per-part bones itself.
  /// </summary>
  new:
    getKey: ('T -> 'K) *
    getParts: ('T -> ModelPart array) *
    getTransform: (Vector3 -> 'T -> Matrix) ->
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
    getMeshesAndMaterial: ('T -> struct (PrimitiveMesh * Material3D) array) *
    getTransform: (CellRect -> Vector3 -> 'T -> Matrix) ->
      InstancedRenderContext<'T, 'K>

  /// <summary>
  /// Returns pooled snapshot arrays to <see cref="T:System.Buffers.ArrayPool`1"/>
  /// and clears internal tracking state. Call once per frame <b>before</b>
  /// invoking <c>RenderInstanced</c> or <c>RenderWindowInstanced</c>.
  /// </summary>
  /// <remarks>
  /// Skippable if GC pressure from instanced rendering is acceptable,
  /// but recommended for steady-state zero-alloc rendering.
  /// </remarks>
  member ResetFrameBuffers: unit -> unit
  /// <summary>
  /// Fills the context from every populated cell of a 2D footprint grid —
  /// square or hex — and emits the instanced draws, one per key. Each cell is
  /// its own instance, so a cell that covers several cells draws at one cell;
  /// use the occupancy member for those.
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
    shaderForKey: ('K -> Graphics.Effect voption) ->
      unit

  /// <summary>
  /// <c>RenderInstanced</c> with an occupancy and per-key effect scoping, like
  /// <c>RenderInstancedWithEffect</c>.
  /// </summary>
  member RenderInstancedWithEffect:
    buffer: RenderBuffer3D *
    grid: CellGrid2D<'T> *
    occupancy: Occupancy *
    shaderForKey: ('K -> Graphics.Effect voption) ->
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
    shaderForKey: ('K -> Graphics.Effect voption) ->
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
    shaderForKey: ('K -> Graphics.Effect voption) ->
      unit

  member internal EmitInstanced: buffer: RenderBuffer3D -> unit

  /// <summary>
  /// Emits instanced draws with one <c>BeginEffect</c>/<c>EndEffect</c> scope per grid
  /// key when <paramref name="shaderForKey"/> returns <c>ValueSome</c>. <c>ValueNone</c>
  /// falls through to the default PBR instanced path for that key. Ignores any
  /// per-sub-mesh resolver to avoid nesting effect scopes.
  /// </summary>
  member internal EmitInstancedWithEffect:
    buffer: RenderBuffer3D * shaderForKey: ('K -> Graphics.Effect voption) ->
      unit
