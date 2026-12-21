namespace Mibo.Elmish

open System
open System.Collections.Generic
open System.IO
open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Audio
open Microsoft.Xna.Framework.Content
open Microsoft.Xna.Framework.Media
open Mibo.Audio

/// <summary>
/// Where a registered sound or music track loads from. The choice is explicit
/// and typed — no fallback guessing from the file extension.
/// </summary>
/// <remarks>
/// <para>
/// <c>Pipeline</c> loads an MGCB-compiled asset through the game's
/// <c>ContentManager</c> — the guaranteed path: every format the pipeline
/// imports works, on every DesktopGL/WindowsDX backend.
/// </para>
/// <para>
/// <c>File</c> loads a loose file from disk at runtime. Sound effects support
/// WAV (RIFF) files only; music goes through <c>Song.FromUri</c>, which uses
/// the platform decoders (the file the path points to must ship with the
/// game — copy it to the output directory yourself).
/// </para>
/// </remarks>
type Source =
  /// <summary>An MGCB asset name, loaded with <c>content.Load</c> (no extension — e.g. <c>"audio/jump"</c>).</summary>
  | Pipeline of string
  /// <summary>A loose file path, relative to the working directory (e.g. <c>"music/overworld.ogg"</c>).</summary>
  | File of string

/// <summary>
/// Per-key playback entry: the loaded <see cref="T:Microsoft.Xna.Framework.Audio.SoundEffect"/>
/// plus its 8-instance ring played round-robin. The cursor always advances,
/// so the 9th playback of a key steals the slot of the oldest one.
/// </summary>
/// <remarks>
/// <para>
/// The instance slots are created lazily — slot k on the k-th play of the
/// key — because every created slot is a live XAudio2 <c>SourceVoice</c> on
/// WindowsDX (device limit: 512) and banks can hold many keys. A key that
/// never plays costs nothing; the cursor cycles in order, so the created
/// slots are always <c>0 .. Cursor</c>.
/// </para>
/// <para>
/// Each slot carries its own pooled <c>AudioEmitter</c> and a 3D flag,
/// allocated once at registration — <c>Play3D</c> never allocates. Arming a
/// slot always sets the flag (2D plays clear it, 3D plays set it), so the
/// per-frame re-attenuation sweep never applies a stale emitter over a fresh
/// playback, and a slot can never be tracked twice. The per-entry
/// <c>Has3D</c> flag turns the per-frame sweep into one bool read for keys
/// (and whole banks) that never play in 3D.
/// </para>
/// </remarks>
[<Struct>]
type private SlotSpatialMode =
  | Flat
  | Native3D
  | Manual3D

type private SoundBankEntry = {
  Effect: SoundEffect
  Instances: SoundEffectInstance[]
  Emitters: AudioEmitter[]
  ManualEmitters: AudioEmitter3D[]
  BaseVoices: Voice[]
  SlotMode: SlotSpatialMode[]
  mutable Cursor: int
  mutable Has3D: bool
}

/// <summary>The state of the single music channel, tracked alongside <c>MediaPlayer.State</c> so both backends apply the same seek rule.</summary>
type private MusicChannelState =
  /// <summary>No track selected, or stopped by StopMusic or a fade-out.</summary>
  | Stopped
  /// <summary>A track is playing.</summary>
  | Playing
  /// <summary>A track is parked at its position.</summary>
  | Paused

/// <summary>
/// Legacy MonoGame-specific 3D audio surface extending <see cref="T:Mibo.Audio.IAudio"/>
/// with <c>Microsoft.Xna.Framework.Vector3</c> signatures. Portable 3D audio is
/// now part of <see cref="T:Mibo.Audio.IAudio"/> (<c>SetListener3D</c>,
/// <c>SetSpatialConfig</c>, <c>SpatialConfig</c>, and <c>Play3D</c> using
/// <c>System.Numerics.Vector3</c> and <c>SpatialMode</c>); <c>MonoGameAudio</c>
/// remains registered alongside <c>IAudio</c> for backward compatibility and
/// stays synced with <c>IAudio</c>'s listener, <c>DistanceScale</c>, and
/// <c>DopplerScale</c>.
/// </summary>
type MonoGameAudio =
  inherit IAudio

  /// <summary>Sets where the listener hears from: the camera is the usual choice. Call again as it moves; playing 3D sounds re-attenuate on the next tick.</summary>
  /// <param name="position">Listener position in world units.</param>
  /// <param name="forward">Listener facing direction (unit length).</param>
  /// <param name="up">Listener up direction (unit length).</param>
  /// <param name="velocity">Listener velocity in world units per second (drives Doppler shift).</param>
  abstract SetListener:
    position: Vector3 * forward: Vector3 * up: Vector3 * velocity: Vector3 ->
      unit

  /// <summary>Plays a registered sound positioned at an emitter in 3D: distance attenuation, panning, and Doppler shift come from the listener/emitter geometry. Pan from the voice is ignored — geometry decides it.</summary>
  /// <param name="key">The game-vocabulary key the sound was registered under.</param>
  /// <param name="emitterPosition">Emitter position in world units.</param>
  /// <param name="emitterVelocity">Emitter velocity in world units per second (drives Doppler shift). Defaults to zero.</param>
  /// <param name="voice">Volume and pitch knobs; Volume scales the distance-attenuated result. Defaults to <c>Voice.center</c>.</param>
  abstract Play3D:
    key: string *
    emitterPosition: Vector3 *
    ?emitterVelocity: Vector3 *
    ?voice: Voice ->
      unit

  /// <summary>Scales world units to the distances at which 3D sounds attenuate. Wraps <c>SoundEffect.DistanceScale</c>.</summary>
  abstract DistanceScale: float32 with get, set

  /// <summary>Scales the Doppler effect strength for 3D sounds (0 = off). Wraps <c>SoundEffect.DopplerScale</c>.</summary>
  abstract DopplerScale: float32 with get, set

/// <summary>
/// The MonoGame-backed <see cref="T:Mibo.Audio.IAudio"/>: pipeline/loose-file
/// sound and music registration, an 8-instance ring per sound, the single
/// MediaPlayer music channel, 3D audio, and the fade state machine driven by
/// <see cref="M:Mibo.Audio.IAudio.Tick"/>.
/// </summary>
/// <remarks>
/// <para>
/// Register entries right after the host registers the service (the
/// <c>MonoGameProgram.withBank</c> builder does this for MVU programs) — the
/// assets load at that point, before user <c>init</c> runs. A missing
/// pipeline asset throws there, at startup, where a configuration mistake
/// belongs.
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
  new: content: ContentManager -> AudioService
  /// <summary>Registers a sound effect from a pipeline asset or a loose WAV file. Loading a key twice keeps the first registration.</summary>
  /// <param name="key">The game-vocabulary key to play the sound with (e.g. "jump").</param>
  /// <param name="source">The <see cref="T:Mibo.Elmish.Source"/> to load from.</param>
  member RegisterSound: key: string * source: Source -> unit
  /// <summary>Registers a music track from a pipeline asset or a loose file. Loading a key twice keeps the first registration.</summary>
  /// <param name="key">The game-vocabulary key to start the track with (e.g. "overworld").</param>
  /// <param name="source">The <see cref="T:Mibo.Elmish.Source"/> to load from.</param>
  member RegisterMusic: key: string * source: Source -> unit
  /// <summary>Registers a looping sound for named looping channels from a pipeline asset or a loose WAV file. Loading a key twice keeps the first registration.</summary>
  /// <param name="key">The game-vocabulary key to play on a named loop channel (e.g. "ambience").</param>
  /// <param name="source">The <see cref="T:Mibo.Elmish.Source"/> to load from.</param>
  member RegisterLoop: key: string * source: Source -> unit
  /// <summary>Advances music fades and 3D re-attenuation by one frame. The host calls this every frame; calling it yourself double-steps the fades.</summary>
  /// <param name="dt">Elapsed seconds since the last frame.</param>
  member Tick: dt: float32 -> unit
  /// <summary>Disposes the instance ring and the loose-file sounds and songs. Pipeline assets stay owned by the ContentManager.</summary>
  member Dispose: unit -> unit
  interface IAudio
  interface MonoGameAudio
