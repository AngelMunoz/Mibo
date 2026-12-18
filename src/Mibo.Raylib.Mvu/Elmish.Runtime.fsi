namespace Mibo.Elmish

open System
open System.Collections.Generic
open Raylib_cs
open Mibo.Audio
open Mibo.Diagnostics
open Mibo.Input
open Mibo.Windowing

/// <summary>
/// The raylib-backed game host. Owns the window/audio lifecycle and delegates
/// message processing to a shared <see cref="T:Mibo.Elmish.ElmishLoop`2"/>.
/// </summary>
type RaylibGame<'Model, 'Msg> =
  new: program: Program<'Model, 'Msg> -> RaylibGame<'Model, 'Msg>
  member Run: unit -> unit
