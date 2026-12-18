namespace Mibo.Elmish.Graphics3D.Pipelines

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Graphics
open MonoGame.Framework.Utilities
open Mibo.Elmish.Graphics3D

module Opacity =
  /// <summary>True on the OpenGL backend, which has no vertex texture fetch — skinned +
  /// instanced draws fall back to per-instance skinned draws there (their transparency
  /// classification is per part/instance, not per batch).</summary>
  val inline isOpenGLBackend: unit -> bool

  /// <summary>
  /// Which instances of an instanced command a staging pass keeps. The per-instance tint
  /// alpha makes single instances semi-transparent while their neighbors stay opaque, so
  /// transparency is decided per instance: an instance is opaque when its tint alpha is 255
  /// (instances past the colors array clamp to white, matching the staging contract). The
  /// filter applies at row-staging time — the kept instances' rows are written compacted,
  /// and the command's arrays and palette layout stay untouched.
  /// </summary>
  [<RequireQualifiedAccess>]
  type InstanceOpacityFilter =
    | All
    | OpaqueOnly
    | TransparentOnly

  /// <summary>
  /// Which parts (draw units) of a skinned + instanced command a pass keeps: the parts whose
  /// resolved material is opaque, the transparent ones, or all. Materials resolve per part
  /// (<c>All</c> override or authored part material / <c>PerMesh</c> resolver), so a command
  /// with mixed part opacities draws its opaque parts inline (shadows, depth writes) and
  /// defers only its transparent parts.
  /// </summary>
  [<RequireQualifiedAccess>]
  type SkinnedInstancedUnitFilter =
    | All
    | OpaqueOnly
    | TransparentOnly

  /// Sort key for a deferred instanced batch: squared distance from the camera to the
  /// average instance translation. The batch sorts as one unit; ordering between its
  /// instances stays submission order (the accepted batch-level approximation).
  val inline instanceCentroidDistanceSq:
    cameraPos: Vector3 * transforms: Matrix array * count: int -> float32

  /// <summary>
  /// Count-aware whole-batch probe: true when any of the first <paramref name="count"/>
  /// instances has a tint alpha below 255. The count matters — a colors array longer than
  /// the clamped instance count must not classify instances that never draw.
  /// </summary>
  val inline anyTransparentInstanceColor:
    colors: Color array voption * count: int -> bool

  /// <summary>
  /// The per-instance split decision in one scan: how many of the first
  /// <paramref name="count"/> instances are transparent (tint alpha below 255), and the
  /// squared distance from <paramref name="cameraPos"/> to the transparent instances'
  /// centroid — the deferred subset's sort key. Zero transparent instances returns
  /// <c>(0, 0)</c>; null transforms or colors return <c>(0, 0)</c> (nothing to split).
  /// </summary>
  val inline instanceSubsetStats:
    cameraPos: Vector3 *
    transforms: Matrix array *
    colors: Color array voption *
    count: int ->
      struct (int * float32)

  /// <summary>
  /// One walk over the model's parts: (any part transparent, any part opaque, any part
  /// invisible) under the override, resolved exactly as the forward pass resolves
  /// materials. Transparent is <c>0 &lt; Opacity &lt; 1</c>, invisible is
  /// <c>Opacity &lt;= 0</c> — the shadow collector must tell them apart: neither
  /// casts, but only a command whose every part is opaque may take the merged fast
  /// path (an invisible part must not ride a merged group). Whole-model <c>All</c>
  /// short-circuits all three.
  /// </summary>
  val animatedModelPartOpacityMix:
    model: Model * matOverride: MaterialOverride voption ->
      struct (bool * bool * bool)
