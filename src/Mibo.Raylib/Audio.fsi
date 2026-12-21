namespace Mibo.Elmish

open System
open System.Collections.Generic
open System.IO
open Raylib_cs
open Mibo.Audio

/// <summary>
/// Per-key playback entry: the loaded <c>Sound</c> plus the alias pool played
/// round-robin. The cursor always advances, so the 9th playback of a key
/// steals the slot of the oldest one.
/// </summary>
type private SoundBankEntry = {
  Source: Sound
  Aliases: Sound[]
  Emitters: AudioEmitter3D[]
  BaseVoices: Voice[]
  SlotIs3D: bool[]
  mutable Cursor: int
  mutable Has3D: bool
}

/// <summary>The state of the single music channel, tracked because raylib cannot distinguish a paused stream from a stopped one.</summary>
type private MusicChannelState =
  /// <summary>No track selected, or stopped by StopMusic or a fade-out.</summary>
  | Stopped
  /// <summary>A track is playing.</summary>
  | Playing
  /// <summary>A track is parked at its position.</summary>
  | Paused

/// <summary>
/// The raylib-backed <see cref="T:Mibo.Audio.IAudio"/>: file-path sound/music
/// registration, an 8-alias ring per sound, a single music channel, and the
/// fade state machine driven by <see cref="M:Mibo.Audio.IAudio.Tick"/>.
/// </summary>
/// <remarks>
/// <para>
/// Register entries right after the host registers the service (the
/// <c>RaylibProgram.withBank</c> builder does this for MVU programs) — sounds
/// load into memory at that point, before user <c>init</c> runs.
/// </para>
/// <para>
/// Paths resolve against the game's asset base path when the program set one
/// with <c>withAssetsBasePath</c>, the same rule as the asset service. File
/// formats: WAV, OGG, MP3, FLAC, QOA (whatever the raylib build decodes).
/// </para>
/// <para>
/// Fades interpolate the music channel volume through the Core
/// <see cref="M:Mibo.Audio.Fade.volume"/> helper. A fade to (or below) zero
/// stops the music when it completes. The volume a fade-in returns to is the
/// last one passed to <see cref="M:Mibo.Elmish.AudioService.SetMusicVolume(System.Single)"/>
/// (1.0 if never set). A newly started track cancels any running fade and
/// starts at that same volume — a fade-out ends the track that was playing,
/// it is not a sticky volume.
/// </para>
/// </remarks>
type AudioService =
  new: baseAssetPath: string voption -> AudioService
  /// <summary>Registers a sound effect from a file path. Loading a key twice keeps the first registration. A file that fails to load is skipped (raylib logs a warning) — its key plays nothing.</summary>
  /// <param name="key">The game-vocabulary key to play the sound with (e.g. "jump").</param>
  /// <param name="path">File path (relative to the program's asset base path when one is set).</param>
  member RegisterSound: key: string * path: string -> unit
  /// <summary>Registers a music track from a file path. Loading a key twice keeps the first registration. A file that fails to load is skipped (raylib logs a warning) — the key plays nothing.</summary>
  /// <param name="key">The game-vocabulary key to start the track with (e.g. "overworld").</param>
  /// <param name="path">File path (relative to the program's asset base path when one is set).</param>
  member RegisterMusic: key: string * path: string -> unit
  /// <summary>Registers a looping stream for named looping channels from a file path. Loading a key twice keeps the first registration. A file that fails to load is skipped (raylib logs a warning) — the key plays nothing.</summary>
  /// <param name="key">The game-vocabulary key to play on a named loop channel (e.g. "ambience").</param>
  /// <param name="path">File path (relative to the program's asset base path when one is set).</param>
  member RegisterLoop: key: string * path: string -> unit
  /// <summary>The current music slider value — the volume a fade-in returns to.</summary>
  member MusicVolume: unit -> float32
  /// <summary>Advances music streaming and fade interpolation by one frame. The host calls this every frame; calling it yourself double-steps the music.</summary>
  /// <param name="dt">Elapsed seconds since the last frame.</param>
  member Tick: dt: float32 -> unit
  /// <summary>Unloads every registered sound, alias, and music stream.</summary>
  member Dispose: unit -> unit
  interface IAudio
