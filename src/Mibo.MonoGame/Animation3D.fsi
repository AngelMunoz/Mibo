namespace Mibo.Animation

open System
open System.Collections.Generic
open System.Collections.Frozen
open Assimp
open Microsoft.Xna.Framework
open Mibo.Elmish

/// <summary>
/// A single keyframe: a time offset (in ticks) and a bone transform matrix.
/// </summary>
/// <remarks>
/// Assimp's per-channel TRS keyframes are merged into a single Matrix per bone
/// per keyframe time during clip construction (matching raylib's ModelAnimation
/// frame-poses). This keeps the hot-path interpolation loop simple: one lerp +
/// one matrix multiply per bone.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation3DKeyframe = {
  TimeTicks: float32
  Transform: Matrix
}

/// <summary>
/// A per-bone animation channel: a sorted array of keyframes for one bone.
/// </summary>
[<NoComparison>]
[<Struct>]
type Animation3DChannel = {
  BoneName: string
  Keyframes: Animation3DKeyframe[]
}

/// <summary>
/// A single animation clip with a name, duration (in seconds), and per-bone channels.
/// </summary>
[<NoComparison>]
[<Struct>]
type Animation3DClip = {
  Name: string
  DurationSeconds: float32
  /// <summary>Per-bone channels, keyed by bone name.</summary>
  Channels: IReadOnlyDictionary<string, Animation3DChannel>
  /// <summary>Max keyframe count across all channels (used by the update loop).</summary>
  KeyframeCount: int
}

/// <summary>
/// A loaded set of 3D animation clips extracted from a model file.
/// </summary>
/// <remarks>
/// This is a shared data container — load once, use across multiple
/// <c>Animation3DState</c> instances. Use <c>Animation3DClips.names</c> to
/// discover available animations at runtime.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation3DClips = {
  Clips: Animation3DClip[]
  ClipNames: IReadOnlyDictionary<string, int>
  /// <summary>Backend-neutral clip metadata for the shared Core state machine.</summary>
  ClipsInfo: Animation3DClipsInfo
}

/// <summary>
/// Runtime state for a playing 3D skeletal animation.
/// </summary>
/// <remarks>
/// Each entity that needs independent animation must have its own
/// <c>Animation3DState</c>. Call <c>computeBonePalette</c> after <c>update</c>
/// to get the bone matrices for <c>Draw3D.drawSkinnedMesh</c>.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation3DState = {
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

/// <summary>
/// A mesh with skeleton data for GPU skinning.
/// </summary>
/// <remarks>
/// Load once from an Assimp <c>Scene</c> via <c>AnimatedMesh.fromScene</c>, then
/// share across all entities that use the same mesh. Each entity computes its
/// own bone matrices via <c>AnimatedMesh.computeBoneMatrices</c> and passes
/// them to <c>Draw3D.drawSkinnedMesh</c>.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AnimatedMesh = {
  BoneCount: int
  BoneNames: string[]
  /// <summary>Index of each bone's parent in <c>BoneNames</c>, or -1 for a root bone.</summary>
  /// <remarks>
  /// Built from the Assimp node tree so <c>computeBonePalette</c> can compose
  /// parent chains (local pose × parent world pose). Without this, child bones
  /// move in isolation — the classic "exploding joints" symptom.
  /// </remarks>
  BoneParents: int[]
  InverseBindPose: Matrix[]
  /// <summary>Per-bone bind LOCAL pose (node-local transform from the Assimp node tree,
  /// in MonoGame row-vector convention — transposed like <c>InverseBindPose</c>).</summary>
  /// <remarks>
  /// Used by <c>computeBonePalette</c> as the fallback for bones that a clip does NOT
  /// animate. Falling back to <c>Matrix.Identity</c> here (the old behavior) collapsed
  /// every channelless bone to the skeleton origin: in clips like 'idle'/'jump' that
  /// animate only a subset of bones, the unanimated root/legs snapped to origin and
  /// dragged their descendants there, making limbs vanish. The bind local pose holds
  /// the bone at its authored rest position instead, so unanimated limbs stay put.
  /// </remarks>
  BindLocalPoses: Matrix[]
  /// <summary>Bone indices sorted by ascending hierarchy depth (parents before children).</summary>
  /// <remarks>
  /// Depends only on <c>BoneParents</c>, so it is precomputed once at load and reused
  /// every frame by <c>computeBonePalette</c> — avoids the per-frame depth recursion and
  /// sort that the hot path would otherwise pay.
  /// </remarks>
  BoneOrder: int[]
  /// <summary>Bone name → bone index lookup for <c>BoneRef.ByName</c> queries.</summary>
  /// <remarks>
  /// Built once at load from <c>BoneNames</c>; retained on the record so bone
  /// queries and attachment draws can resolve names without re-walking the array.
  /// </remarks>
  BoneLookup: IReadOnlyDictionary<string, int>
}

/// <summary>
/// One evaluated pose of an animated mesh: the per-bone model-space world
/// transforms for the current frame plus the shader skinning palette derived
/// from them.
/// </summary>
/// <remarks>
/// Produced once per instance per frame by <c>Animation3DState.computePose</c>
/// (or <c>AnimatedModel.computePose</c>) and shared between the skinned draw
/// (<c>Palette</c>) and any number of bone queries / attachment draws
/// (<c>WorldPoses</c>). The caller owns the value — there is no per-frame
/// caching on <c>Animation3DState</c>.
/// All matrices are in MonoGame's row-vector convention, consumed as-is
/// (no transpose/inversion anywhere in the query/attachment path).
/// </remarks>
[<NoComparison>]
[<Struct>]
type BonePose = {
  /// <summary>Model-space bone transform for the current frame, per bone.</summary>
  /// <remarks>Mutable so <c>computePoseInto</c> can grow the backing array in place
  /// on first use (or skeleton change) and reuse it thereafter — no per-frame
  /// allocation after warmup. Caller-owned; never aliased across frames.</remarks>
  mutable WorldPoses: Matrix[]
  /// <summary>Skinning palette: <c>InverseBindPose[i] * WorldPoses[i]</c>, per bone.</summary>
  /// <remarks>Mutable for the same reason as <c>WorldPoses</c> — grown in place by
  /// <c>computePoseInto</c> and reused.</remarks>
  mutable Palette: Matrix[]
} with

  /// <summary>A pose with no bones. Use as the starting point for
  /// <c>computePoseInto</c> — arrays are grown on first use and reused
  /// on subsequent calls, so no per-frame allocation after the first frame.</summary>
  static member empty: BonePose

/// <summary>Query functions for <see cref="T:Mibo.Animation.BonePose"/>.</summary>
module BonePose =
  /// <summary>
  /// Get the model-space world transform of a bone by index, bounds-checked.
  /// Returns <c>ValueNone</c> when <paramref name="index"/> is outside the pose.
  /// </summary>
  val inline worldAt: index: int -> pose: BonePose -> Matrix voption

  /// <summary>
  /// Get the model-space world transform of a bone by name.
  /// Returns <c>ValueNone</c> when the mesh has no bone with that name.
  /// </summary>
  val inline tryGetWorld:
    name: string -> mesh: AnimatedMesh -> pose: BonePose -> Matrix voption

module Animation3DClips =
  /// <summary>
  /// Create a clip set from an Assimp <c>Scene</c> loaded via
  /// <c>AssimpContext.ImportFile</c>.
  /// </summary>
  /// <remarks>
  /// This is the MonoGame analog of raylib's <c>LoadModelAnimations</c> +
  /// <c>Animation3DClips.fromModelAnimations</c>. The <c>Scene</c> is parsed once;
  /// the resulting <c>Animation3DClips</c> is shared across all entities.
  /// </remarks>
  val fromScene: scene: Scene -> Animation3DClips

  /// <summary>
  /// Try to get the index for an animation name.
  /// </summary>
  val inline tryGetClipIndex:
    name: string -> clips: Animation3DClips -> int voption

  /// <summary>Get the list of animation names in this clip set.</summary>
  val inline names: clips: Animation3DClips -> string array
  /// <summary>Get the number of animation clips.</summary>
  val inline count: clips: Animation3DClips -> int
  /// <summary>Check if the clip set has no animations.</summary>
  val inline isEmpty: clips: Animation3DClips -> bool

module Animation3DState =
  /// <summary>Create a new 3D animation state starting on the specified clip.</summary>
  /// <param name="clips">The loaded animation clip set.</param>
  /// <param name="clipName">The name of the animation to start on.</param>
  /// <param name="fps">The animation playback speed in frames per second.</param>
  val create:
    clips: Animation3DClips ->
    clipName: string ->
    fps: float32 ->
      Animation3DState

  /// <summary>Create a new 3D animation state starting on the specified clip index.</summary>
  val createByIndex:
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
  /// <remarks>Call from your Elmish update function each frame. Does not compute
  /// bone matrices — use <c>computeBonePalette</c> after.</remarks>
  val inline update:
    deltaSeconds: float32 -> state: Animation3DState -> Animation3DState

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

  /// Resolved channels for one clip, one entry per mesh the clip was posed
  /// against: each entry's channels are the clip's channel for that mesh's
  /// bone <c>i</c> (an empty channel when the clip doesn't animate that bone).
  /// Built once per (clip, mesh) pair via the string-keyed <c>Channels</c>
  /// dictionary — the per-frame pose loop then samples by bone index instead
  /// of paying a dictionary lookup per bone per instance. A clip shared across
  /// meshes keeps every mesh's entry instead of evicting and rebuilding the
  /// resolved array per frame. The hit path is allocation-free and lock-free.
  type private BoneChannelCache =
    private new: unit -> BoneChannelCache

    /// <summary>The resolved channel array for <paramref name="boneNames"/>
    /// (mesh identity is the <c>BoneNames</c> array reference), built and
    /// appended on first use. Safe for concurrent use: the hit path is
    /// lock-free; only a first-seen mesh takes the Monitor.</summary>
    member private GetChannels:
      boneNames: string array *
      channels: IReadOnlyDictionary<string, Animation3DChannel> ->
        Animation3DChannel array

  /// <summary>
  /// Compute the full bone pose for the current animation frame: per-bone
  /// model-space world transforms plus the shader skinning palette.
  /// </summary>
  /// <remarks>
  /// This is the MonoGame analog of raylib's <c>UpdateModelAnimation</c>. Instead
  /// of mutating the model, it returns a <c>BonePose</c> the caller owns and
  /// shares between the skinned draw (<c>Palette</c>, passed to
  /// <c>Draw3D.drawSkinnedMesh</c>) and bone queries / attachment draws
  /// (<c>WorldPoses</c>). Each palette entry is
  /// <c>InverseBindPose[i] * WorldPoses[i]</c> — the standard skinning palette.
  /// When blending, the two clips' bone matrices are linearly interpolated by
  /// <c>BlendProgress</c>. One evaluation per instance per frame serves draw +
  /// queries + attachments.
  /// </remarks>
  val computePoseInto:
    mesh: AnimatedMesh ->
    state: Animation3DState ->
    existing: BonePose ->
      BonePose

  /// <summary>
  /// Compute the full bone pose for the current animation frame: per-bone
  /// model-space world transforms plus the shader skinning palette.
  /// </summary>
  /// <remarks>
  /// This is the MonoGame analog of raylib's <c>UpdateModelAnimation</c>. Instead
  /// of mutating the model, it returns a <c>BonePose</c> the caller owns and
  /// shares between the skinned draw (<c>Palette</c>, passed to
  /// <c>Draw3D.drawSkinnedMesh</c>) and bone queries / attachment draws
  /// (<c>WorldPoses</c>). Each palette entry is
  /// <c>InverseBindPose[i] * WorldPoses[i]</c> — the standard skinning palette.
  /// When blending, the two clips' bone matrices are linearly interpolated by
  /// <c>BlendProgress</c>. One evaluation per instance per frame serves draw +
  /// queries + attachments.
  /// </remarks>
  val computePose: mesh: AnimatedMesh -> state: Animation3DState -> BonePose

  /// <summary>
  /// Compute the bone matrix palette for the current animation frame.
  /// </summary>
  /// <remarks>
  /// Returns <c>(computePose mesh state).Palette</c>. Use <c>computePose</c>
  /// directly when the per-bone world poses are also needed (bone queries,
  /// attachment draws) so one evaluation serves everything.
  /// </remarks>
  val inline computeBonePalette:
    mesh: AnimatedMesh -> state: Animation3DState -> Matrix array

module AnimatedMesh =
  /// <summary>
  /// Extract an <c>AnimatedMesh</c> from an Assimp <c>Scene</c>.
  /// </summary>
  /// <remarks>
  /// Reads bone names and inverse-bind (offset) matrices from the first mesh
  /// that has bones. Returns <c>ValueNone</c> if no mesh has bones.
  /// </remarks>
  val fromScene: scene: Scene -> AnimatedMesh voption
  /// <summary>
  /// Resolve a bone name to its bone index. Returns <c>ValueNone</c> when the
  /// mesh has no bone with that name — missing bones are never an error.
  /// </summary>
  val inline tryFindBoneIndex: name: string -> mesh: AnimatedMesh -> int voption

  /// <summary>
  /// Compute bone matrices for a given animation clip and frame.
  /// </summary>
  /// <remarks>
  /// This is pure math — does not mutate the model. The result can be passed
  /// directly to <c>Draw3D.drawSkinnedMesh</c> for GPU skinning. The algorithm
  /// matches raylib's <c>UpdateModelAnimation</c>: interpolates keyframes (lerp),
  /// builds TRS matrices (already merged into keyframes), and multiplies by the
  /// inverse bind pose.
  ///
  /// NOTE: this is the legacy single-frame path with NO parent-chain composition —
  /// channelless bones fall back to their raw inverse-bind (lines below), which is
  /// correct only for clips that animate every bone in isolation. The animated-model
  /// draw path uses <c>computeBonePalette</c> instead (which composes parents AND falls
  /// back to the bind local pose), so this path is retained for API completeness but
  /// is not exercised by the forward pipeline.
  /// </remarks>
  val computeBoneMatrices:
    clip: Animation3DClip ->
    frame: float32 ->
    mesh: AnimatedMesh ->
      Matrix array

/// <summary>
/// Runtime state for a single animated 3D entity. The 3D analog of the 2D
/// <c>AnimatedSprite</c>. Holds the model to draw, the shared skeleton data
/// (<c>ValueNone</c> if the model has no bones), and the live animation state.
/// </summary>
/// <remarks>
/// Store one per entity in your Elmish model. Use the <c>AnimatedModel</c> module
/// (<c>create</c>/<c>update</c>/<c>play</c>/...) to advance state, and
/// <c>Draw3D.drawAnimatedModel</c> to draw — the DSL computes the bone palette
/// from the state so you never handle a <c>Matrix[]</c> directly.
/// </remarks>
[<NoComparison>]
[<Struct>]
type AnimatedModel = {
  /// <summary>The MonoGame model to draw (meshes/textures from the content pipeline).</summary>
  Model: Microsoft.Xna.Framework.Graphics.Model

  /// <summary>
  /// Shared skeleton data (bone names, parents, inverse-bind). <c>ValueNone</c> if the
  /// model has no bones — <c>drawAnimatedModel</c> then falls back to a static draw.
  /// </summary>
  Mesh: AnimatedMesh voption

  /// <summary>Live playback state (current clip, frame, blend, speed, loop).</summary>
  State: Animation3DState
}

/// <summary>Pure update functions for <see cref="T:Mibo.Animation.AnimatedModel"/>.</summary>
/// <remarks>
/// Mirrors the 2D <c>AnimatedSprite</c> module. Each function returns a new
/// <c>AnimatedModel</c>. Playback delegates to <see cref="T:Mibo.Animation.Animation3DState"/>;
/// bone computation happens at draw time, not here.
/// </remarks>
module AnimatedModel =
  /// <summary>Create an animated model starting on the named clip.</summary>
  /// <param name="model">The MonoGame model (meshes/textures).</param>
  /// <param name="mesh">Shared skeleton data (ValueNone for a boneless model).</param>
  /// <param name="clips">Shared animation clip set (from <c>IAssets.ModelAnimations</c>).</param>
  /// <param name="clipName">The animation to start on (falls back to clip 0 if absent).</param>
  /// <param name="fps">Playback speed in frames per second.</param>
  val inline create:
    model: Graphics.Model ->
    mesh: AnimatedMesh voption ->
    clips: Animation3DClips ->
    clipName: string ->
    fps: float32 ->
      AnimatedModel

  /// <summary>Advance playback by delta seconds. Pure; returns a new state.</summary>
  val inline update: deltaSeconds: float32 -> am: AnimatedModel -> AnimatedModel
  /// <summary>Play an animation by name. Resets the frame if switching clips.</summary>
  val inline play: clipName: string -> am: AnimatedModel -> AnimatedModel
  /// <summary>Play by clip index (zero string allocation).</summary>
  val inline playByIndex: clipIndex: int -> am: AnimatedModel -> AnimatedModel
  /// <summary>Play only if not already playing it.</summary>
  val inline playIfNot: clipName: string -> am: AnimatedModel -> AnimatedModel

  /// <summary>Start blending toward a target animation.</summary>
  val inline blendTo:
    clipName: string -> duration: float32 -> am: AnimatedModel -> AnimatedModel

  /// <summary>Is the current animation finished? (always false for looping).</summary>
  val inline isFinished: am: AnimatedModel -> bool
  /// <summary>Is currently playing the specified animation?</summary>
  val inline isPlaying: clipName: string -> am: AnimatedModel -> bool
  /// <summary>Force restart the current animation.</summary>
  val inline restart: am: AnimatedModel -> AnimatedModel
  /// <summary>Total duration of the current clip in seconds at the current speed.</summary>
  val inline duration: am: AnimatedModel -> float32
  /// <summary>Name of the current clip.</summary>
  val inline currentClipName: am: AnimatedModel -> string
  /// <summary>Set the playback speed multiplier.</summary>
  val inline withSpeed: speed: float32 -> am: AnimatedModel -> AnimatedModel
  /// <summary>Set whether the current clip loops.</summary>
  val inline withLoop: loop: bool -> am: AnimatedModel -> AnimatedModel
  /// <summary>
  /// Evaluate the model's pose for the current frame: per-bone world
  /// transforms plus the skinning palette. <c>ValueNone</c> when the model
  /// has no skeleton (<c>am.Mesh</c> is <c>ValueNone</c>).
  /// </summary>
  /// <remarks>
  /// Compute this once per instance per frame and share the result between
  /// the skinned draw (<c>Draw.animatedModel(..., pose)</c>) and any bone
  /// queries / attachment draws — the caller owns the <c>BonePose</c> value.
  /// </remarks>
  val inline computePose: am: AnimatedModel -> BonePose voption

  /// <summary>
  /// Compute the bone pose into caller-owned arrays (zero per-frame allocation
  /// after the first call). Pass the previous frame's <c>BonePose</c> (or
  /// <c>BonePose.empty</c> on the first call) — arrays are grown on demand
  /// and reused on subsequent calls. Returns <c>ValueNone</c> when the model
  /// has no skeleton.
  /// </summary>
  val inline computePoseInto:
    am: AnimatedModel -> existing: BonePose -> BonePose voption

  /// <summary>
  /// Get the current model-space world transform of a bone, addressed by name
  /// or index. <c>ValueNone</c> when the model has no skeleton or the bone is
  /// missing — missing bones are never an error.
  /// </summary>
  /// <remarks>
  /// Convenience that recomputes the pose on every call. When several bones
  /// are queried in the same frame, use <c>computePose</c> once and query the
  /// resulting <c>BonePose</c> with <c>BonePose.worldAt</c> /
  /// <c>BonePose.tryGetWorld</c> instead.
  /// </remarks>
  val inline tryGetBoneWorld:
    bone: BoneRef -> am: AnimatedModel -> Matrix voption
