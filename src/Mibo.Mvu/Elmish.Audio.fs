namespace Mibo.Elmish

open Mibo.Audio

// ─────────────────────────────────────────────────────────────────────────────
// Audio commands: the MVU helpers over the portable IAudio service.
//
// Every helper resolves IAudio with GameContext.tryGetService and yields
// Cmd.none when the service is absent — headless programs and test runs play
// no sound and need no audio device. One effect closure per command, same
// cost profile as Cmd.ofEffect.
//
// Keys are game vocabulary ("jump", "overworld") — whatever the program
// registered in its bank via withBank. There are no mix groups: a sound-effect
// "bus" is model state the game multiplies into the voice at the play site,
// and music is a single channel with one live knob (setMusicVolume).
// ─────────────────────────────────────────────────────────────────────────────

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
  let play (ctx: GameContext) (key: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.Play key))
    | ValueNone -> Cmd.none

  /// <summary>Plays the sound registered under <paramref name="key"/> with per-play knobs.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the sound was registered under in the bank.</param>
  /// <param name="voice">Volume, pan, and pitch for this playback (start from <see cref="M:Mibo.Audio.Voice.center"/> and update fields).</param>
  let playWith (ctx: GameContext) (key: string) (voice: Voice) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.Play(key, voice)))
    | ValueNone -> Cmd.none

  /// <summary>Stops every playing sound effect. Music keeps playing.</summary>
  /// <param name="ctx">The game context.</param>
  let stopAll(ctx: GameContext) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.StopAllSounds()))
    | ValueNone -> Cmd.none

  /// <summary>Sets the 3D listener pose and velocity (typically the active camera).</summary>
  let setListener3D (ctx: GameContext) (listener: AudioListener3D) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.SetListener3D listener))
    | ValueNone -> Cmd.none

  /// <summary>Sets the active 3D spatialization configuration (default mode, attenuation model, distances, Doppler).</summary>
  let setSpatialConfig
    (ctx: GameContext)
    (config: SpatialConfig3D)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.SetSpatialConfig config))
    | ValueNone -> Cmd.none

  /// <summary>Plays a registered sound positioned in 3D space with the default voice and active spatial mode.</summary>
  let play3D
    (ctx: GameContext)
    (key: string)
    (emitter: AudioEmitter3D)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.Play3D(key, emitter)))
    | ValueNone -> Cmd.none

  /// <summary>Plays a registered sound positioned in 3D space with base voice knobs (Volume and Pitch; Pan comes from geometry) and the active spatial mode.</summary>
  let play3DWith
    (ctx: GameContext)
    (key: string)
    (emitter: AudioEmitter3D)
    (voice: Voice)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.Play3D(key, emitter, voice)))
    | ValueNone -> Cmd.none

  /// <summary>Plays a registered sound positioned in 3D space with an explicit <see cref="T:Mibo.Audio.SpatialMode"/> override.</summary>
  let play3DInMode
    (ctx: GameContext)
    (key: string)
    (emitter: AudioEmitter3D)
    (mode: SpatialMode)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.Play3D(key, emitter, mode)))
    | ValueNone -> Cmd.none

  /// <summary>Plays a registered sound positioned in 3D space with base voice knobs and an explicit <see cref="T:Mibo.Audio.SpatialMode"/> override.</summary>
  let play3DWithMode
    (ctx: GameContext)
    (key: string)
    (emitter: AudioEmitter3D)
    (voice: Voice)
    (mode: SpatialMode)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.Play3D(key, emitter, voice, mode)))
    | ValueNone -> Cmd.none

  /// <summary>Starts the music registered under <paramref name="key"/> as the background track, looping. Replaces the track that is playing.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the track was registered under in the bank.</param>
  let playMusic (ctx: GameContext) (key: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.PlayMusic key))
    | ValueNone -> Cmd.none

  /// <summary>Starts the music registered under <paramref name="key"/> once through, then stops. Replaces the track that is playing.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="key">The key the track was registered under in the bank.</param>
  let playMusicOnce (ctx: GameContext) (key: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.PlayMusicOnce key))
    | ValueNone -> Cmd.none

  /// <summary>Stops the music and resets it to its start.</summary>
  /// <param name="ctx">The game context.</param>
  let stopMusic(ctx: GameContext) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.StopMusic()))
    | ValueNone -> Cmd.none

  /// <summary>Pauses the music at the current position.</summary>
  /// <param name="ctx">The game context.</param>
  let pauseMusic(ctx: GameContext) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.PauseMusic()))
    | ValueNone -> Cmd.none

  /// <summary>Resumes the music from where it was paused.</summary>
  /// <param name="ctx">The game context.</param>
  let resumeMusic(ctx: GameContext) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.ResumeMusic()))
    | ValueNone -> Cmd.none

  /// <summary>Seeks the music to an absolute time in seconds.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">The position to jump to, counted from the track start.</param>
  let seekMusic (ctx: GameContext) (seconds: float32) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.SeekMusic seconds))
    | ValueNone -> Cmd.none

  /// <summary>Sets the music volume live — the music slider. This is also the volume a later <see cref="M:Mibo.Elmish.Audio.fadeMusicIn"/> fades to.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="volume">Music volume (1.0 = full, 0.0 = silent).</param>
  let setMusicVolume (ctx: GameContext) (volume: float32) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.SetMusicVolume volume))
    | ValueNone -> Cmd.none

  /// <summary>Fades the music in over <paramref name="seconds"/>, toward the current music slider value — the last volume passed to <see cref="M:Mibo.Elmish.Audio.setMusicVolume"/> (1.0 if never set), read from the service.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  let fadeMusicIn (ctx: GameContext) (seconds: float32) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      let target = audio.MusicVolume()
      Cmd.ofEffect(Effect(fun _ -> audio.FadeMusic(target, seconds)))
    | ValueNone -> Cmd.none

  /// <summary>Fades the music out over <paramref name="seconds"/>; the music stops when the fade completes.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  let fadeMusicOut (ctx: GameContext) (seconds: float32) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.FadeMusic(0.0f, seconds)))
    | ValueNone -> Cmd.none

  /// <summary>Plays the loop registered under <paramref name="key"/> on the named <paramref name="channel"/>, looping. Replaces any track currently playing on that channel.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The game-chosen channel name (e.g. "ambience").</param>
  /// <param name="key">The key the loop was registered under in the bank.</param>
  let playLoop (ctx: GameContext) (channel: string) (key: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.PlayLoop(channel, key)))
    | ValueNone -> Cmd.none

  /// <summary>Stops the named looping <paramref name="channel"/> and resets it to its start.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to stop.</param>
  let stopLoop (ctx: GameContext) (channel: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.StopLoop channel))
    | ValueNone -> Cmd.none

  /// <summary>Stops every active named looping channel. Sound effects and the primary music channel keep playing.</summary>
  /// <param name="ctx">The game context.</param>
  let stopAllLoops(ctx: GameContext) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.StopAllLoops()))
    | ValueNone -> Cmd.none

  /// <summary>Pauses the named looping <paramref name="channel"/> at its current position.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to pause.</param>
  let pauseLoop (ctx: GameContext) (channel: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.PauseLoop channel))
    | ValueNone -> Cmd.none

  /// <summary>Resumes the named looping <paramref name="channel"/> from where it was paused.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name to resume.</param>
  let resumeLoop (ctx: GameContext) (channel: string) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio -> Cmd.ofEffect(Effect(fun _ -> audio.ResumeLoop channel))
    | ValueNone -> Cmd.none

  /// <summary>Sets the volume of the named looping <paramref name="channel"/> live. This is also the volume a later <see cref="M:Mibo.Elmish.Audio.fadeLoopIn"/> fades to.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="volume">Channel volume (1.0 = full, 0.0 = silent).</param>
  let setLoopVolume
    (ctx: GameContext)
    (channel: string)
    (volume: float32)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.SetLoopVolume(channel, volume)))
    | ValueNone -> Cmd.none

  /// <summary>Fades the named looping <paramref name="channel"/> in over <paramref name="seconds"/>, toward the current channel slider value (1.0 if never set).</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  let fadeLoopIn
    (ctx: GameContext)
    (channel: string)
    (seconds: float32)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      let target = audio.LoopVolume channel
      Cmd.ofEffect(Effect(fun _ -> audio.FadeLoop(channel, target, seconds)))
    | ValueNone -> Cmd.none

  /// <summary>Fades the named looping <paramref name="channel"/> out over <paramref name="seconds"/>; the channel stops when the fade completes.</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="channel">The channel name.</param>
  /// <param name="seconds">Fade duration in seconds.</param>
  let fadeLoopOut
    (ctx: GameContext)
    (channel: string)
    (seconds: float32)
    : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.FadeLoop(channel, 0.0f, seconds)))
    | ValueNone -> Cmd.none

  /// <summary>Sets the master volume that scales the whole mix — every sound effect, the music channel, and every named looping channel, live (see <see cref="M:Mibo.Audio.IAudio.SetMasterVolume"/>).</summary>
  /// <param name="ctx">The game context.</param>
  /// <param name="volume">Master volume (1.0 = full).</param>
  let setMasterVolume (ctx: GameContext) (volume: float32) : Cmd<'Msg> =
    match GameContext.tryGetService<IAudio> ctx with
    | ValueSome audio ->
      Cmd.ofEffect(Effect(fun _ -> audio.SetMasterVolume volume))
    | ValueNone -> Cmd.none
