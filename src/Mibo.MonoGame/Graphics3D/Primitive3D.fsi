namespace Mibo.Elmish.Graphics3D

open System
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics

/// <summary>
/// Effectless procedural geometry — the MonoGame analog of raylib's universal <c>Mesh</c>.
/// Wraps a <see cref="T:Microsoft.Xna.Framework.Graphics.VertexBuffer"/> +
/// <see cref="T:Microsoft.Xna.Framework.Graphics.IndexBuffer"/> plus a primitive count.
/// </summary>
/// <remarks>
/// <b>Per §4.1 of the monogame3d plan</b>, <c>PrimitiveMesh</c> is the unit that
/// <c>Material3D</c> (the PBR-param carrier) is allowed to pair with — unlike
/// <c>ModelMeshPart</c>, it owns no <c>Effect</c>, so there is no material conflation.
/// The pipeline (<c>ForwardPipeline</c>) binds the active camera matrices and lighting
/// onto a <c>BasicEffect</c> (B5/B6) or the custom PBR <c>Effect</c> (B9) when drawing.
/// </remarks>
type PrimitiveMesh = {

  /// <summary>Vertex buffer holding <see cref="T:Microsoft.Xna.Framework.Graphics.VertexPositionNormalTexture"/> vertices.</summary>
  Vertices: VertexBuffer

  /// <summary>Index buffer (16-bit, <c>IndexElementSize.SixteenBits</c>).</summary>
  Indices: IndexBuffer

  /// <summary>Number of triangles (primitive count for <c>DrawIndexedPrimitives</c>).</summary>
  PrimitiveCount: int

  /// <summary>
  /// Local-space bounding sphere (unit primitives centered on origin). Used by the shadow
  /// pass to frustum-cull caster meshes per light (B11). Transform by the draw's world matrix
  /// to get the world-space sphere.
  /// </summary>
  Bounds: BoundingSphere
} with

  /// <summary>
  /// Draws this primitive with a configured effect. Binds the vertex/index buffers,
  /// applies each pass of the effect's current technique, and issues a single
  /// <c>DrawIndexedPrimitives</c> per pass. The caller is responsible for setting
  /// <c>World</c>/<c>View</c>/<c>Projection</c> (and lighting) on the effect first.
  /// </summary>
  member Draw: gd: GraphicsDevice * effect: Effect -> unit
  /// <summary>Releases the underlying GPU buffers. Idempotent.</summary>
  member Dispose: unit -> unit
  interface IDisposable

/// <summary>
/// Per-instance vertex data for hardware instancing: a 4×4 world matrix packed as four
/// <see cref="T:Microsoft.Xna.Framework.Vector4"/> rows (stream 1, instanceFrequency = 1).
/// </summary>
/// <remarks>
/// Matches <c>Shaders/Instanced.fx</c>'s <c>TEXCOORD1..4</c> inputs. The instance
/// <c>VertexDeclaration</c> declares usage indices 1–4 so it does not collide with
/// <see cref="T:Microsoft.Xna.Framework.Graphics.VertexPositionNormalTexture"/>'s own
/// <c>TEXCOORD0</c> on stream 0.
/// </remarks>
[<NoComparison>]
[<Struct>]
type VertexInstanceWorld = {

  /// <summary>Row 0 of the per-instance world matrix (M11, M12, M13, M14).</summary>
  Row0: Vector4

  /// <summary>Row 1 of the per-instance world matrix (M21, M22, M23, M24).</summary>
  Row1: Vector4

  /// <summary>Row 2 of the per-instance world matrix (M31, M32, M33, M34).</summary>
  Row2: Vector4

  /// <summary>Row 3 of the per-instance world matrix (M41, M42, M43, M44).</summary>
  Row3: Vector4
} with

  /// <summary>Constructs a per-instance vertex from a world <see cref="T:Microsoft.Xna.Framework.Matrix"/>.</summary>
  static member Create: world: Matrix -> VertexInstanceWorld
  interface IVertexType

/// <summary>Static backing field for the lazily-initialized <see cref="T:Microsoft.Xna.Framework.Graphics.VertexDeclaration"/>.</summary>
/// <summary>
/// Per-instance vertex data for colored hardware instancing: a 4×4 world matrix packed as four
/// <see cref="T:Microsoft.Xna.Framework.Vector4"/> rows plus a per-instance color
/// (stream 1, instanceFrequency = 1).
/// </summary>
/// <remarks>
/// Matches the <c>InstancedColor</c> techniques in <c>Shaders/ForwardPbr.fx</c> and
/// <c>Shaders/Instanced.fx</c>: the world rows arrive on <c>TEXCOORD1..4</c> (the same
/// <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorld"/> contract) and the color on
/// <c>TEXCOORD5</c>. Usage indices 1–5 avoid <c>TEXCOORD0</c> (owned by the mesh's own
/// texture coords on stream 0). A user effect inside a <c>beginEffect</c> scope may declare
/// <c>float4 InstanceColor : TEXCOORD5</c> in its <c>Instanced</c> technique to read the color.
/// </remarks>
[<NoComparison>]
[<Struct>]
type VertexInstanceWorldColor = {

  /// <summary>Row 0 of the per-instance world matrix (M11, M12, M13, M14).</summary>
  Row0: Vector4

  /// <summary>Row 1 of the per-instance world matrix (M21, M22, M23, M24).</summary>
  Row1: Vector4

  /// <summary>Row 2 of the per-instance world matrix (M31, M32, M33, M34).</summary>
  Row2: Vector4

  /// <summary>Row 3 of the per-instance world matrix (M41, M42, M43, M44).</summary>
  Row3: Vector4

  /// <summary>Per-instance color multiplier (normalized RGBA, TEXCOORD5).</summary>
  Color: Vector4
} with

  /// <summary>Constructs a per-instance vertex from a world <see cref="T:Microsoft.Xna.Framework.Matrix"/>
  /// and a tint <see cref="T:Microsoft.Xna.Framework.Color"/>.</summary>
  static member Create: world: Matrix * color: Color -> VertexInstanceWorldColor
  interface IVertexType

/// <summary>Static backing field for the lazily-initialized <see cref="T:Microsoft.Xna.Framework.Graphics.VertexDeclaration"/>.</summary>
/// <summary>
/// Per-instance vertex data for skinned hardware instancing: a 4×4 world matrix packed as four
/// <see cref="T:Microsoft.Xna.Framework.Vector4"/> rows plus the instance's row offset into the
/// bone-palette texture (stream 1, instanceFrequency = 1).
/// </summary>
/// <remarks>
/// Matches the <c>SkinnedInstanced</c> techniques in <c>Shaders/ForwardPbr.fx</c> and
/// <c>Shaders/DepthShadow.fx</c>: the world rows arrive on <c>TEXCOORD1..4</c> (the same
/// <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorld"/> contract) and the palette row on
/// <c>TEXCOORD6</c> (<see cref="T:Microsoft.Xna.Framework.Graphics.VertexElementFormat.Single"/>
/// at byte offset 64). Usage indices 1–4 and 6 avoid <c>TEXCOORD0</c> (owned by the mesh's own
/// texture coords on stream 0) and <c>TEXCOORD5</c> (the per-instance color slot, used by
/// <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorldPaletteColor"/>). The OpenGL backend
/// has no vertex texture fetch — there the pipeline falls back to per-instance skinned draws.
/// </remarks>
[<NoComparison>]
[<Struct>]
type VertexInstanceWorldPalette = {

  /// <summary>Row 0 of the per-instance world matrix (M11, M12, M13, M14).</summary>
  Row0: Vector4

  /// <summary>Row 1 of the per-instance world matrix (M21, M22, M23, M24).</summary>
  Row1: Vector4

  /// <summary>Row 2 of the per-instance world matrix (M31, M32, M33, M34).</summary>
  Row2: Vector4

  /// <summary>Row 3 of the per-instance world matrix (M41, M42, M43, M44).</summary>
  Row3: Vector4

  /// <summary>The instance's row in the bone-palette texture (TEXCOORD6).</summary>
  PaletteOffset: float32
} with

  /// <summary>Constructs a per-instance vertex from a world <see cref="T:Microsoft.Xna.Framework.Matrix"/>
  /// and the instance's bone-palette texture row.</summary>
  static member Create:
    world: Matrix * paletteOffset: float32 -> VertexInstanceWorldPalette

  interface IVertexType

/// <summary>Static backing field for the lazily-initialized <see cref="T:Microsoft.Xna.Framework.Graphics.VertexDeclaration"/>.</summary>
/// <summary>
/// Per-instance vertex data for colored skinned hardware instancing: a 4×4 world matrix
/// packed as four <see cref="T:Microsoft.Xna.Framework.Vector4"/> rows, a per-instance color,
/// and the instance's row offset into the bone-palette texture (stream 1, instanceFrequency = 1).
/// </summary>
/// <remarks>
/// Matches the <c>SkinnedInstancedColor</c> technique in <c>Shaders/ForwardPbr.fx</c>: the
/// world rows arrive on <c>TEXCOORD1..4</c>, the color on <c>TEXCOORD5</c> (byte offset 64, the
/// same slot <see cref="T:Mibo.Elmish.Graphics3D.VertexInstanceWorldColor"/> uses), and the
/// palette row on <c>TEXCOORD6</c> (byte offset 80,
/// <see cref="T:Microsoft.Xna.Framework.Graphics.VertexElementFormat.Single"/>).
/// </remarks>
[<NoComparison>]
[<Struct>]
type VertexInstanceWorldPaletteColor = {

  /// <summary>Row 0 of the per-instance world matrix (M11, M12, M13, M14).</summary>
  Row0: Vector4

  /// <summary>Row 1 of the per-instance world matrix (M21, M22, M23, M24).</summary>
  Row1: Vector4

  /// <summary>Row 2 of the per-instance world matrix (M31, M32, M33, M34).</summary>
  Row2: Vector4

  /// <summary>Row 3 of the per-instance world matrix (M41, M42, M43, M44).</summary>
  Row3: Vector4

  /// <summary>Per-instance color multiplier (normalized RGBA, TEXCOORD5).</summary>
  Color: Vector4

  /// <summary>The instance's row in the bone-palette texture (TEXCOORD6).</summary>
  PaletteOffset: float32
} with

  /// <summary>Constructs a per-instance vertex from a world <see cref="T:Microsoft.Xna.Framework.Matrix"/>,
  /// a tint <see cref="T:Microsoft.Xna.Framework.Color"/>, and the instance's bone-palette texture row.</summary>
  static member Create:
    world: Matrix * color: Color * paletteOffset: float32 ->
      VertexInstanceWorldPaletteColor

  interface IVertexType

/// <summary>Static backing field for the lazily-initialized <see cref="T:Microsoft.Xna.Framework.Graphics.VertexDeclaration"/>.</summary>
/// <summary>
/// Pre-generated primitive meshes for 3D rendering. The MonoGame analog of raylib's
/// <c>GenMeshCube</c>/<c>GenMeshSphere</c>/etc. — there is no native generator, so these
/// are built once from <see cref="T:Microsoft.Xna.Framework.Graphics.VertexPositionNormalTexture"/>
/// arrays.
/// </summary>
/// <remarks>
/// Unlike the raylib canonical (which exposes module-level <c>let</c> values), the MonoGame
/// port needs a <see cref="T:Microsoft.Xna.Framework.Graphics.GraphicsDevice"/> to construct
/// the GPU buffers, so call <c>Primitive3D.create gd</c> once at startup and hold the result.
/// Each mesh is unit-sized (cube 1³, sphere r=1, etc.); scale via the draw transform.
/// </remarks>
module Primitive3D =
  /// <summary>A bundle of the six unit primitives. Build once and hold.</summary>
  type PrimitiveSet = {

    /// <summary>Unit cube (1×1×1, centered on origin).</summary>
    Cube: PrimitiveMesh

    /// <summary>Unit sphere (radius 1, 32×32 segments).</summary>
    Sphere: PrimitiveMesh

    /// <summary>Unit cylinder (radius 1, height 1, 32 segments).</summary>
    Cylinder: PrimitiveMesh

    /// <summary>Unit plane (1×1, on XY, normal +Z).</summary>
    Plane: PrimitiveMesh

    /// <summary>Torus (inner radius 0.5, outer 1.0, 32×32).</summary>
    Torus: PrimitiveMesh

    /// <summary>Unit cone (base radius 1, height 1, 32 segments).</summary>
    Cone: PrimitiveMesh
  }

  /// <summary>Creates all six unit primitives, uploading their GPU buffers once.</summary>
  /// <param name="gd">The graphics device used to allocate the vertex/index buffers.</param>
  /// <returns>A <see cref="T:Mibo.Elmish.Graphics3D.Primitive3D.PrimitiveSet"/> holding the six meshes.</returns>
  val create: gd: GraphicsDevice -> PrimitiveSet
