namespace Mibo.Elmish

open Mibo.Audio

/// <summary>
/// Audio commands for MVU programs: play sound effects with per-play knobs,
/// drive the single music channel (play, pause, seek, fades), and set
/// volumes. Resolve nothing yourself — the helpers find the host-registered
/// <see cref="T:Mibo.Audio.IAudio"/> service through the
/// <see cref="T:Mibo.Elmish.GameContext"/>.
/// </summary>
/// <remarks>
/// <para>
/// The sounds and tracks are registered in the program's bank
/// (<c>RaylibProgram.withBank</c> / <c>MonoGameProgram.withBank</c>) before
/// <c>init</c> runs. Playing an unregistered key is a silent no-op, as is
/// every helper when no audio service is registered (headless runs).
/// </para>
/// <para>
/// <c>fadeMusicIn</c> fades toward the last volume passed to
/// <c>setMusicVolume</c> (1.0 if never set), so the music slider and fades
/// compose: <c>setMusicVolume ctx 0.8f</c> once, then
/// <c>fadeMusicIn ctx 2.0f</c> after every track start.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// | Jump -&gt; { model with Vy = jumpSpeed }, Audio.play ctx "jump"
/// | LevelStart -&gt;
///     model,
///     Cmd.batch
///       [ Audio.playMusic ctx "overworld"
///         Audio.fadeMusicIn ctx 2.0f ]
/// </code>
/// </example>
[<RequireQualifiedAccess>]
module Audio =
  /// <summary>Plays the sound registered under <paramref name="key"/> with the default voice.</summary>
  /// <param name="ctx">The game context (the helpers resolve the audio service from it).</param>
  /// <param name="key">The key the sound was registered under in the bank.</param>
  val play: ctx: GameContext -> key: string -> Cmd<'Msg>
  /// <summary>Plays the sound registered under <paramref name="key"/> with per-play knobs.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the sound was registered under in the bank.</param>
  /// <param name="voice">Volume, pan, and pitch for this playback (start from <see cref="M:Mibo.Audio.Voice.center"/> and update fields).</param>
  val playWith: ctx: GameContext -> key: string -> voice: Voice -> Cmd<'Msg>
  /// <summary>Stops every playing sound effect. Music keeps playing.</summary>
  /// <param name="ctx">The game context.</param>
  val stopAll: ctx: GameContext -> Cmd<'Msg>
  /// <summary>Sets the 3D listener pose and velocity (typically the active camera).</summary>
  val setListener3D: ctx: GameContext -> listener: AudioListener3D -> Cmd<'Msg>
  /// <summary>Sets the active 3D spatialization configuration (default mode, attenuation model, distances, Doppler).</summary>
  val setSpatialConfig: ctx: GameContext -> config: SpatialConfig3D -> Cmd<'Msg>

  /// <summary>Plays a registered sound positioned in 3D space with the default voice and active spatial mode.</summary>
  val play3D:
    ctx: GameContext -> key: string -> emitter: AudioEmitter3D -> Cmd<'Msg>

  /// <summary>Plays a registered sound positioned in 3D space with base voice knobs (Volume and Pitch; Pan comes from geometry) and the active spatial mode.</summary>
  val play3DWith:
    ctx: GameContext ->
    key: string ->
    emitter: AudioEmitter3D ->
    voice: Voice ->
      Cmd<'Msg>

  /// <summary>Plays a registered sound positioned in 3D space with an explicit <see cref="T:Mibo.Audio.SpatialMode"/> override.</summary>
  val play3DInMode:
    ctx: GameContext ->
    key: string ->
    emitter: AudioEmitter3D ->
    mode: SpatialMode ->
      Cmd<'Msg>

  /// <summary>Plays a registered sound positioned in 3D space with base voice knobs and an explicit <see cref="T:Mibo.Audio.SpatialMode"/> override.</summary>
  val play3DWithMode:
    ctx: GameContext ->
    key: string ->
    emitter: AudioEmitter3D ->
    voice: Voice ->
    mode: SpatialMode ->
      Cmd<'Msg>

  /// <summary>Starts the music registered under <paramref name="key"/> as the background track, looping. Replaces the track that is playing.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the track was registered under in the bank.</param>
  val playMusic: ctx: GameContext -> key: string -> Cmd<'Msg>
  /// <summary>Starts the music registered under <paramref name="key"/> once through, then stops. Replaces the track that is playing.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the track was registered under in the bank.</param>
  val playMusicOnce: ctx: GameContext -> key: string -> Cmd<'Msg>
  /// <summary>Stops the music and resets it to its start.</summary>
  /// <param name="ctx">The game context.</param>
  val stopMusic: ctx: GameContext -> Cmd<'Msg>
  /// <summary>Pauses the music at the current position.</summary>
  /// <param name="ctx">The game context.</param>
  val pauseMusic: ctx: GameContext -> Cmd<'Msg>
  /// <summary>Resumes the music from where it was paused.</summary>
  /// <param name="ctx">The game context.</param>
  val resumeMusic: ctx: GameContext -> Cmd<'Msg>
  /// <summary>Seeks the music to an absolute time in seconds.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">The position to jump to, counted from the track start.</param>
  val seekMusic: ctx: GameContext -> seconds: float32 -> Cmd<'Msg>
  /// <summary>Sets the music volume live — the music slider. This is also the volume a later <see cref="M:Mibo.Elmish.Audio.fadeMusicIn"/> fades to.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="volume">Music volume (1.0 = full, 0.0 = silent).</param>
  val setMusicVolume: ctx: GameContext -> volume: float32 -> Cmd<'Msg>
  /// <summary>Fades the music in over <paramref name="seconds"/>, toward the current music slider value — the last volume passed to <see cref="M:Mibo.Elmish.Audio.setMusicVolume"/> (1.0 if never set), read from the service.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  val fadeMusicIn: ctx: GameContext -> seconds: float32 -> Cmd<'Msg>
  /// <summary>Fades the music out over <paramref name="seconds"/>; the music stops when the fade completes.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  val fadeMusicOut: ctx: GameContext -> seconds: float32 -> Cmd<'Msg>
  /// <summary>Plays the loop registered under <paramref name="key"/> on the named <paramref name="channel"/>, looping. Replaces any track currently playing on that channel.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The game-chosen channel name (e.g. "ambience").</param>
  /// <param name="key">The key the loop was registered under in the bank.</param>
  val playLoop: ctx: GameContext -> channel: string -> key: string -> Cmd<'Msg>
  /// <summary>Stops the named looping <paramref name="channel"/> and resets it to its start.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to stop.</param>
  val stopLoop: ctx: GameContext -> channel: string -> Cmd<'Msg>
  /// <summary>Stops every active named looping channel. Sound effects and the primary music channel keep playing.</summary>
  /// <param name="ctx">The game context.</param>
  val stopAllLoops: ctx: GameContext -> Cmd<'Msg>
  /// <summary>Pauses the named looping <paramref name="channel"/> at its current position.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to pause.</param>
  val pauseLoop: ctx: GameContext -> channel: string -> Cmd<'Msg>
  /// <summary>Resumes the named looping <paramref name="channel"/> from where it was paused.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to resume.</param>
  val resumeLoop: ctx: GameContext -> channel: string -> Cmd<'Msg>

  /// <summary>Sets the volume of the named looping <paramref name="channel"/> live. This is also the volume a later <see cref="M:Mibo.Elmish.Audio.fadeLoopIn"/> fades to.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="volume">Channel volume (1.0 = full, 0.0 = silent).</param>
  val setLoopVolume:
    ctx: GameContext -> channel: string -> volume: float32 -> Cmd<'Msg>

  /// <summary>Fades the named looping <paramref name="channel"/> in over <paramref name="seconds"/>, toward the current channel slider value (1.0 if never set).</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  val fadeLoopIn:
    ctx: GameContext -> channel: string -> seconds: float32 -> Cmd<'Msg>

  /// <summary>Fades the named looping <paramref name="channel"/> out over <paramref name="seconds"/>; the channel stops when the fade completes.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  val fadeLoopOut:
    ctx: GameContext -> channel: string -> seconds: float32 -> Cmd<'Msg>

  /// <summary>Sets the master volume that scales the whole mix — every sound effect, the music channel, and every named looping channel, live (see <see cref="M:Mibo.Audio.IAudio.SetMasterVolume"/>).</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="volume">Master volume (1.0 = full).</param>
  val setMasterVolume: ctx: GameContext -> volume: float32 -> Cmd<'Msg>
