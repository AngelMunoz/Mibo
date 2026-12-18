namespace Mibo.Animation

open System
open System.Collections.Generic

/// <summary>
/// Backend-neutral animation clip metadata. Carries only what the playback clock
/// needs: clip names and their keyframe counts.
/// </summary>
/// <remarks>
/// Build this from your backend's loaded clip data at load time. The backend
/// keeps its own rich clip objects alongside for bone sampling; this struct is
/// the shareable subset the state machine reads.
/// </remarks>
[<NoComparison>]
[<Struct>]
type Animation3DClipsInfo = {
  /// <summary>Map of clip name to index (resolved at load time for zero-allocation playback).</summary>
  ClipNames: IReadOnlyDictionary<string, int>

  /// <summary>Clip names indexed by clip index (reverse lookup for currentClipName).</summary>
  ClipNamesByIndex: string[]

  /// <summary>Keyframe count per clip, indexed by clip index. Read by the clock loop each frame.</summary>
  KeyFrameCounts: int[]
}

/// <summary>Functions for building and querying <see cref="T:Mibo.Animation.Animation3DClipsInfo"/>.</summary>
module Animation3DClipsInfo =
  /// <summary>Build clip info from parallel name and keyframe-count arrays.</summary>
  val create: clipNames: (string * int) array -> Animation3DClipsInfo

  /// <summary>Try to get the index for an animation name.</summary>
  val inline tryGetClipIndex:
    name: string -> clips: Animation3DClipsInfo -> int voption

  /// <summary>Get the list of animation names.</summary>
  val names: clips: Animation3DClipsInfo -> string array
  /// <summary>Get the number of animation clips.</summary>
  val inline count: clips: Animation3DClipsInfo -> int
  /// <summary>Check if the clip set is empty.</summary>
  val inline isEmpty: clips: Animation3DClipsInfo -> bool

/// <summary>
/// Addresses a bone of an animated model for pose queries and attachment draws.
/// <c>ByName</c> is the authoring-friendly path (resolved through the mesh's
/// name→index lookup); <c>ByIndex</c> is the fast path (no lookup).
/// A missing bone is never an error: queries return <c>ValueNone</c> and
/// attachment draws emit no command.
/// </summary>
[<RequireQualifiedAccess; Struct>]
type BoneRef =
  /// <summary>Look the bone up by its authored name (e.g. "Hand_R").</summary>
  | ByName of name: string
  /// <summary>Address the bone directly by index (zero lookup cost).</summary>
  | ByIndex of index: int

/// <summary>
/// Runtime state for a playing 3D skeletal animation. Pure value — no backend
/// types. Each entity that needs independent animation must have its own copy.
/// </summary>
[<NoComparison>]
[<Struct>]
type Animation3DState = {
  Clips: Animation3DClipsInfo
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

/// <summary>Pure playback functions for <see cref="T:Mibo.Animation.Animation3DState"/>.</summary>
module Animation3DState =
  /// <summary>Create a new animation state starting on the named clip.</summary>
  /// <param name="clips">Clip metadata (names + keyframe counts).</param>
  /// <param name="clipName">The animation to start on (falls back to clip 0 if absent).</param>
  /// <param name="fps">Playback speed in frames per second.</param>
  val create:
    clips: Animation3DClipsInfo ->
    clipName: string ->
    fps: float32 ->
      Animation3DState

  /// <summary>Create a new animation state starting on the specified clip index.</summary>
  val createByIndex:
    clips: Animation3DClipsInfo ->
    clipIndex: int ->
    fps: float32 ->
      Animation3DState

  /// <summary>Play an animation by name. Resets the frame if switching clips.</summary>
  val play: clipName: string -> state: Animation3DState -> Animation3DState
  /// <summary>
  /// Play by clip index (zero string allocation).
  /// </summary>
  /// <remarks>For maximum performance, resolve clip names to indices once at load time.</remarks>
  val playByIndex: clipIndex: int -> state: Animation3DState -> Animation3DState
  /// <summary>Play animation only if not already playing it.</summary>
  val playIfNot: clipName: string -> state: Animation3DState -> Animation3DState

  /// <summary>
  /// Start blending from the current animation to a target animation.
  /// </summary>
  /// <param name="clipName">The animation to blend towards.</param>
  /// <param name="duration">The blend duration in seconds.</param>
  val blendTo:
    clipName: string ->
    duration: float32 ->
    state: Animation3DState ->
      Animation3DState

  /// <summary>Start blending to a target animation by clip index.</summary>
  val blendToByIndex:
    clipIndex: int ->
    duration: float32 ->
    state: Animation3DState ->
      Animation3DState

  /// <summary>Is currently blending between two animations?</summary>
  val inline isBlending: state: Animation3DState -> bool
  /// <summary>Force restart the current animation from the beginning.</summary>
  val restart: state: Animation3DState -> Animation3DState

  /// <summary>
  /// Advance the animation by delta time.
  /// </summary>
  /// <remarks>
  /// Call from your update function each frame. This is pure clock logic — it
  /// does not compute bone matrices or mutate any model. The backend does that
  /// at render time using the updated indices and frames.
  /// </remarks>
  val update:
    deltaSeconds: float32 -> state: Animation3DState -> Animation3DState

  /// <summary>Is the current animation finished? (always false for looping animations).</summary>
  val inline isFinished: state: Animation3DState -> bool
  /// <summary>Is currently playing the specified animation?</summary>
  val isPlaying: clipName: string -> state: Animation3DState -> bool
  /// <summary>Get the total duration of the current clip in seconds at the current speed.</summary>
  val inline duration: state: Animation3DState -> float32
  /// <summary>Get the name of the current animation clip.</summary>
  val currentClipName: state: Animation3DState -> string

  /// <summary>Set the playback speed multiplier.</summary>
  val inline withSpeed:
    speed: float32 -> state: Animation3DState -> Animation3DState

  /// <summary>Set whether the current clip loops.</summary>
  val inline withLoop: loop: bool -> state: Animation3DState -> Animation3DState
