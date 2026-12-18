namespace Mibo.Animation

#nowarn "9"

open System
open System.Collections.Generic
open System.Collections.Frozen
open System.Numerics
open System.Runtime.InteropServices
open FSharp.NativeInterop
open Raylib_cs
open Mibo.Elmish

/// <summary>
/// A loaded set of 3D animation clips extracted from a model file.
/// </summary>
/// <remarks>
/// This is a shared data container — load once, use across multiple <c>Animation3DState</c> instances.
/// Use <c>Animation3DClips.names</c> to discover available animations at runtime.
/// </remarks>
type Animation3DClips = {
  Clips: ModelAnimation[]
  ClipNames: IReadOnlyDictionary<string, int>
  ClipIndices: ModelAnimation[]
  /// <summary>Backend-neutral clip metadata for the shared Core state machine.</summary>
  ClipsInfo: Animation3DClipsInfo
  /// <summary>
  /// Per-clip bone-order remap into the target skeleton's bone order, parallel
  /// to <c>Clips</c>. <c>ValueNone</c> (or an index past this array) means the
  /// clip already follows the target order. When present, the map is indexed by
  /// target bone index and yields the clip's own bone index (-1 = the clip does
  /// not animate that bone). Built by <c>Animation3DClips.merge</c> when clips
  /// come from files with differently-ordered skeletons; consumed by
  /// <c>Animation3DState.computePose</c>. The legacy path (raylib's native
  /// <c>UpdateModelAnimation</c>) cannot remap — it requires same-file clips.
  /// </summary>
  BoneRemaps: (int[] voption)[]
}

/// <summary>
/// Runtime state for a playing 3D skeletal animation.
/// </summary>
/// <remarks>
/// Each entity that needs independent animation must have its own <c>Animation3DState</c>
/// because <c>UpdateModelAnimation</c> mutates the model's bone matrices.
/// For shared-mesh GPU skinning, use the Phase 2 API (AnimatedMesh + DrawSkinnedMesh) instead.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation3DState = {
  Model: Model
  Clips: Animation3DClips
  CurrentClipIndex: int
  CurrentFrame: float32
  Speed: float32
  Loop: bool
  Finished: bool
  BlendTargetIndex: int
  BlendTargetFrame: float32
  BlendProgress: float32
  BlendDuration: float32
}

module Animation3DClips =
  /// <summary>
  /// Create a clip set from an array of loaded <c>ModelAnimation</c> values.
  /// </summary>
  /// <remarks>
  /// Use this after loading animations with <c>Raylib.LoadModelAnimations</c>.
  /// The <c>ModelAnimation</c> values must be copied to an array before passing —
  /// <c>LoadModelAnimations</c> returns a <c>Span</c> which cannot be stored directly.
  /// </remarks>
  val fromModelAnimations: anims: ModelAnimation array -> Animation3DClips
  /// <summary>
  /// Skeleton bone names of a loaded <c>Model</c>, indexed by bone index.
  /// </summary>
  /// <remarks>
  /// raylib 6 clips carry no bone names — a file's animation keyframe poses
  /// follow the bone order of that file's model skeleton, which is what this
  /// reads. Needed per source file when merging clips from multiple files (see
  /// <c>merge</c>).
  /// </remarks>
  val boneNamesOf: model: Model -> string array

  /// <summary>
  /// Build the remap that lets a clip authored against one skeleton bone order
  /// (<paramref name="sourceBoneNames"/>) be sampled against another
  /// (<paramref name="targetBoneNames"/>), matching bones by name.
  /// </summary>
  /// <remarks>
  /// Returns <c>ValueNone</c> when both orders already match (no remap work at
  /// sample time). Otherwise the map is indexed by target bone index and yields
  /// the source bone index, or -1 when the source skeleton has no bone with
  /// that name (the bone samples as its bind pose, like an out-of-range bone).
  /// </remarks>
  val buildBoneRemap:
    sourceBoneNames: string array ->
    targetBoneNames: string array ->
      int array voption

  /// <summary>
  /// Merge animations loaded from different files into one clip set that
  /// samples correctly against the target skeleton's bone order.
  /// </summary>
  /// <remarks>
  /// Asset packs may split clips across rig files whose skeletons order the
  /// same bones differently (e.g. KayKit's Rig_Medium_MovementBasic.glb orders
  /// right-side joints first, Rig_Medium_General.glb left-side first). raylib
  /// keyframe poses are index-based, so a clip from a differently-ordered file
  /// would drive the wrong bones (mirrored limbs). Each entry in
  /// <paramref name="sources"/> pairs one file's skeleton bone names (see
  /// <c>boneNamesOf</c>) with the animations loaded from that same file;
  /// <paramref name="targetBoneNames"/> is the skeleton of the model being
  /// animated. Clips whose source order already matches get no remap.
  /// </remarks>
  val merge:
    targetBoneNames: string array ->
    sources: (string array * ModelAnimation array) array ->
      Animation3DClips

  /// <summary>
  /// Try to get the index for an animation name.
  /// </summary>
  /// <remarks>Use at load time to resolve animation names to indices for zero-allocation playback.</remarks>
  val inline tryGetClipIndex:
    name: string -> clips: Animation3DClips -> int voption

  /// <summary>Get the list of animation names in this clip set.</summary>
  val inline names: clips: Animation3DClips -> string array
  /// <summary>Get the number of animation clips.</summary>
  val inline count: clips: Animation3DClips -> int
  /// <summary>Check if the clip set has no animations.</summary>
  val inline isEmpty: clips: Animation3DClips -> bool

/// <summary>
/// A mesh with skeleton data for GPU skinning.
/// </summary>
/// <remarks>
/// Load once from a <c>Model</c> via <c>AnimatedMesh.fromModel</c>, then share across
/// all entities that use the same mesh. Each entity computes its own bone matrices
/// via <c>AnimatedMesh.computeBoneMatrices</c> and passes them to <c>DrawSkinnedMesh</c>.
/// This avoids per-entity model copies and CPU skinning — the GPU does the vertex transform.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AnimatedMesh = {
  Mesh: Mesh
  BoneCount: int
  /// <summary>Inverse bind pose per bone, in <c>System.Numerics</c> layout — internal
  /// input to pose evaluation; the transposed, upload-ready palette lives on <c>BonePose</c>.</summary>
  InverseBindPose: Matrix4x4[]
  /// <summary>Model-space bind pose per bone (the rest pose captured at load). Bones a
  /// clip doesn't animate fall back to this so they hold their rest position instead of
  /// collapsing to the skeleton origin — same space as raylib's keyframe poses.</summary>
  BindPose: Transform[]
  /// <summary>Authored bone names, indexed by bone index (for <c>BoneRef.ByName</c> lookups).</summary>
  BoneNames: string[]
  /// <summary>Parent bone index per bone (-1 for roots). Informational — raylib keyframe poses are model-space.</summary>
  BoneParents: int[]
  /// <summary>Bone name → bone index lookup used by <c>AnimatedMesh.tryFindBoneIndex</c>.</summary>
  BoneLookup: IReadOnlyDictionary<string, int>
}

/// <summary>
/// The result of evaluating an animated model's pose once: both the model-space
/// bone transforms for the current frame (<c>WorldPoses</c>) and the shader
/// skinning palette (<c>Palette</c>).
/// </summary>
/// <remarks>
/// Compute once per entity per frame via <c>Animation3DState.computePose</c> (or
/// <c>AnimatedModel.computePose</c>) and share it between the skinned draw and any
/// number of bone queries / attachment draws. Both arrays are in raylib's native
/// matrix layout (a <c>Raymath.*</c> matrix is the transpose of the equivalent
/// <c>System.Numerics.Matrix4x4.*</c> matrix): compose <c>WorldPoses</c> with
/// <c>Raymath.MatrixMultiply</c>, never <c>System.Numerics</c> operators, and
/// hand <c>Palette</c> to <c>DrawSkinnedMesh</c> as-is.
/// </remarks>
[<NoComparison>]
[<Struct>]
type BonePose = {
  /// <summary>Model-space bone transforms for the current frame (attachment/query data), raylib-native layout.</summary>
  mutable WorldPoses: Matrix4x4[]
  /// <summary>Skinning palette in System.Numerics row-major layout:
  /// <c>Palette[i] = InverseBindPose[i] * pose[i]</c> (NOT transposed). Handed to
  /// the instanced palette-texture upload verbatim; consumers feeding
  /// <c>SetShaderValueMatrix</c> transpose at upload time.</summary>
  mutable Palette: Matrix4x4[]
} with

  /// <summary>A pose with no bones. Use as the starting point for
  /// <c>computePoseInto</c> — arrays are grown on first use and reused
  /// on subsequent calls, so no per-frame allocation after the first frame.</summary>
  static member empty: BonePose

module Animation3DState =
  /// <summary>Create a new 3D animation state starting on the specified clip.</summary>
  /// <param name="model">The model to animate. Must be a unique instance per entity.</param>
  /// <param name="clips">The loaded animation clip set.</param>
  /// <param name="clipName">The name of the animation to start on.</param>
  /// <param name="fps">The animation playback speed in frames per second.</param>
  /// <remarks>
  /// Also uploads the mesh's bone attribute VBOs when the native raylib build
  /// skipped them (stock NuGet builds do — see <c>SUPPORT_GPU_SKINNING</c>),
  /// so <c>UpdateModelAnimation</c> skinning works out of the box.
  /// </remarks>
  val create:
    model: Model ->
    clips: Animation3DClips ->
    clipName: string ->
    fps: float32 ->
      Animation3DState

  /// <summary>Create a new 3D animation state starting on the specified clip index.</summary>
  /// <remarks>See <c>create</c> — also ensures bone attribute VBOs are uploaded.</remarks>
  val createByIndex:
    model: Model ->
    clips: Animation3DClips ->
    clipIndex: int ->
    fps: float32 ->
      Animation3DState

  /// <summary>Play an animation by name. Resets the frame if switching clips.</summary>
  val inline play:
    clipName: string -> state: Animation3DState -> Animation3DState

  /// <summary>
  /// Play by clip index (zero string allocation).
  /// </summary>
  val inline playByIndex:
    clipIndex: int -> state: Animation3DState -> Animation3DState

  /// <summary>Play animation only if not already playing it.</summary>
  val inline playIfNot:
    clipName: string -> state: Animation3DState -> Animation3DState

  /// <summary>
  /// Start blending from the current animation to a target animation.
  /// </summary>
  /// <param name="clipName">The animation to blend towards.</param>
  /// <param name="duration">The blend duration in seconds.</param>
  val inline blendTo:
    clipName: string ->
    duration: float32 ->
    state: Animation3DState ->
      Animation3DState

  /// <summary>Start blending to a target animation by clip index.</summary>
  val inline blendToByIndex:
    clipIndex: int ->
    duration: float32 ->
    state: Animation3DState ->
      Animation3DState

  /// <summary>Is currently blending between two animations?</summary>
  val inline isBlending: state: Animation3DState -> bool
  /// <summary>Force restart the current animation from the beginning.</summary>
  val inline restart: state: Animation3DState -> Animation3DState

  /// <summary>
  /// Advance the animation by delta time.
  /// </summary>
  /// <remarks>Call from your Elmish update function each frame. Does not apply to the model — use <c>applyToModel</c> after.</remarks>
  val inline update:
    deltaSeconds: float32 -> state: Animation3DState -> Animation3DState

  /// <summary>
  /// Apply the current animation frame to the model's bone matrices.
  /// </summary>
  /// <remarks>
  /// Calls <c>Raylib.UpdateModelAnimation</c> (or <c>UpdateModelAnimationEx</c> when blending)
  /// which mutates the model's internal bone data.
  /// Must be called before rendering with <c>DrawModel</c>.
  /// </remarks>
  val applyToModel: state: Animation3DState -> unit
  /// <summary>Is the current animation finished? (always false for looping animations).</summary>
  val inline isFinished: state: Animation3DState -> bool
  /// <summary>Is currently playing the specified animation?</summary>
  val inline isPlaying: clipName: string -> state: Animation3DState -> bool
  /// <summary>Get the total duration of the current clip in seconds at the current speed.</summary>
  val inline duration: state: Animation3DState -> float32
  /// <summary>Get the name of the current animation clip.</summary>
  val currentClipName: state: Animation3DState -> string

  val inline withSpeed:
    speed: float32 -> state: Animation3DState -> Animation3DState

  val inline withLoop: loop: bool -> state: Animation3DState -> Animation3DState

  /// <summary>
  /// Evaluate the current pose of <paramref name="state"/> on
  /// <paramref name="mesh"/> once, producing both the model-space bone transforms
  /// for the current frame (<c>WorldPoses</c>) and the shader skinning palette
  /// (<c>Palette</c>).
  /// </summary>
  /// <remarks>
  /// Pure math — does not mutate the model (unlike <c>applyToModel</c>). Uses the
  /// same TRS sampling as <c>AnimatedMesh.computeBoneMatrices</c>; when the state
  /// is blending, both clips are sampled and blended by <c>BlendProgress</c>,
  /// mirroring the <c>applyToModel</c> branch. raylib keyframe poses are
  /// model-space, so the world pose is the sampled pose directly (no parent
  /// walk). <c>WorldPoses</c> is transposed into raylib's native matrix layout
  /// (composes with <c>Raymath.*</c> ops); <c>Palette</c> is kept in plain
  /// System.Numerics row-major layout (<c>Palette[i] = InverseBindPose[i] *
  /// pose[i]</c>) so the instanced palette-texture upload can copy the array
  /// verbatim — consumers that upload through <c>SetShaderValueMatrix</c>
  /// transpose at upload time instead.
  /// </remarks>
  val computePoseInto:
    mesh: AnimatedMesh ->
    state: Animation3DState ->
    existing: BonePose ->
      BonePose

  /// <summary>
  /// Compute the full bone pose for the current animation frame.
  /// </summary>
  /// <remarks>
  /// Keyframe poses are already model-space, so no parent-chain composition is
  /// needed (unlike the MonoGame backend). <c>WorldPoses</c> is transposed into
  /// raylib's native matrix layout (composes with <c>Raymath.*</c> ops);
  /// <c>Palette</c> is kept in plain System.Numerics row-major layout
  /// (<c>Palette[i] = InverseBindPose[i] * pose[i]</c>) so the instanced
  /// palette-texture upload can copy the array verbatim.
  /// </remarks>
  val inline computePose:
    mesh: AnimatedMesh -> state: Animation3DState -> BonePose

module AnimatedMesh =
  /// <summary>
  /// Extract an <c>AnimatedMesh</c> from a loaded <c>Model</c>.
  /// </summary>
  /// <remarks>
  /// The model must have been loaded from a file that contains skeleton data (glb/gltf/iqm).
  /// Returns <c>ValueNone</c> if the model has no bones.
  /// </remarks>
  val fromModel: model: Model -> AnimatedMesh voption
  /// <summary>
  /// Try to find the index of a bone by its authored name.
  /// Returns <c>ValueNone</c> when the mesh has no bone with that name.
  /// </summary>
  val inline tryFindBoneIndex: name: string -> mesh: AnimatedMesh -> int voption

  /// <summary>
  /// Compute bone matrices for a given animation clip and frame.
  /// </summary>
  /// <remarks>
  /// This is pure math — does not mutate the model. The result can be passed
  /// directly to <c>DrawSkinnedMesh</c> for GPU skinning.
  /// The algorithm matches raylib's <c>UpdateModelAnimation</c>:
  /// interpolates keyframes (lerp/slerp), builds TRS matrices, and multiplies
  /// by the inverse bind pose. The result is kept in plain System.Numerics
  /// row-major layout (<c>InverseBindPose[i] * pose[i]</c>, NOT transposed) so
  /// the instanced palette-texture upload copies it verbatim; consumers that
  /// upload through <c>SetShaderValueMatrix</c> transpose at upload time.
  /// <c>clip</c> is sampled by raw bone index — this path does NOT apply the
  /// bone-order remaps built by <c>Animation3DClips.merge</c>. Clips from a
  /// merged clip set must be played through <c>Animation3DState.computePose</c>
  /// (or <c>AnimatedModel</c>), the only remap-aware path; feeding a merged
  /// clip here drives the wrong bones (typically seen as mirrored limbs).
  /// </remarks>
  val computeBoneMatrices:
    clip: ModelAnimation ->
    frame: float32 ->
    mesh: AnimatedMesh ->
      Matrix4x4 array

/// <summary>Pose query functions for <see cref="T:Mibo.Animation.BonePose"/>.</summary>
module BonePose =
  /// <summary>
  /// Get the model-space world transform of a bone by index.
  /// Bounds-checked — returns <c>ValueNone</c> for out-of-range indices.
  /// </summary>
  val inline worldAt: index: int -> pose: BonePose -> Matrix4x4 voption

  /// <summary>
  /// Get the model-space world transform of a bone by name.
  /// Returns <c>ValueNone</c> when the mesh has no bone with that name.
  /// </summary>
  val tryGetWorld:
    name: string -> mesh: AnimatedMesh -> pose: BonePose -> Matrix4x4 voption

/// <summary>
/// An animated model: shared skeleton/mesh data plus a per-entity playback state.
/// </summary>
/// <remarks>
/// This is the opt-in <b>GPU skinning path</b>: drawing an <c>AnimatedModel</c>
/// emits <c>DrawSkinnedMesh</c> commands with a bone palette instead of mutating
/// the model via <c>UpdateModelAnimation</c>, so the same model can be drawn with
/// several different poses in one frame. The legacy bare
/// <see cref="T:Mibo.Animation.Animation3DState"/> path keeps mutating the model
/// and keeps working unchanged.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AnimatedModel = {
  /// <summary>The shared skeleton/mesh data (load once per model).</summary>
  Mesh: AnimatedMesh
  /// <summary>The per-entity playback state. Also carries the raylib <c>Model</c> the meshes are drawn from.</summary>
  State: Animation3DState
}

/// <summary>Creation, pose evaluation, and bone queries for <see cref="T:Mibo.Animation.AnimatedModel"/>.</summary>
module AnimatedModel =
  /// <summary>Create an animated model from shared mesh data and a playback state.</summary>
  val inline create:
    mesh: AnimatedMesh -> state: Animation3DState -> AnimatedModel

  /// <summary>
  /// Evaluate the model's current pose once. Share the result between the skinned
  /// draw and any number of bone queries / attachment draws this frame.
  /// </summary>
  val inline computePose: am: AnimatedModel -> BonePose

  /// <summary>
  /// Compute the bone pose into caller-owned arrays (zero per-frame allocation
  /// after the first call). Pass the previous frame's <c>BonePose</c> (or
  /// <c>BonePose.empty</c> on the first call) — arrays are grown on demand
  /// and reused on subsequent calls.
  /// </summary>
  val inline computePoseInto:
    am: AnimatedModel -> existing: BonePose -> BonePose

  /// <summary>
  /// Get the model-space world transform of a bone in the current frame.
  /// Returns <c>ValueNone</c> for unknown bones.
  /// </summary>
  /// <remarks>
  /// Recomputes the pose on every call — for multiple queries in one frame,
  /// call <c>computePose</c> once and use <c>BonePose.worldAt</c> /
  /// <c>BonePose.tryGetWorld</c> instead.
  /// </remarks>
  val inline tryGetBoneWorld:
    bone: BoneRef -> am: AnimatedModel -> Matrix4x4 voption
