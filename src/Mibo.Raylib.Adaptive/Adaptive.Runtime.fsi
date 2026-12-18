namespace Mibo.Adaptive

open System
open Raylib_cs
open Mibo.Audio
open Mibo.Input
open Mibo.Elmish
open Mibo.Diagnostics
open Mibo.Windowing

/// <summary>
/// The raylib-backed host for adaptive programs. Owns the window/audio
/// lifecycle like <see cref="T:Mibo.Elmish.RaylibGame`2"/> and delegates the
/// per-frame simulation to an <see cref="T:Mibo.Adaptive.AdaptiveHeadless`1"/>
/// runner.
/// </summary>
/// <remarks>
/// Construct one with an <see cref="T:Mibo.Adaptive.AdaptiveProgram`1"/> and
/// call <c>Run()</c>. Each frame: poll input, check for resize, <c>Step</c> the
/// runner (which runs the program's Update phase and forces the frame), then
/// draw the renderers with the forced frame. The frame's transient views are
/// valid until the next <c>Step</c>, so the draw window is exactly the gap
/// between them.
/// </remarks>
type AdaptiveRaylibGame<'Frame> =
  new: program: AdaptiveProgram<'Frame> -> AdaptiveRaylibGame<'Frame>
  /// <summary>Run the host: open the window, drive the frame loop, then tear down.</summary>
  member Run: unit -> unit
