namespace Mibo.Windowing

open System
open System.Runtime.InteropServices
open Mibo.Elmish

/// One accessibility feature: its SystemParametersInfo get/set actions and the
/// size of its struct, which starts with cbSize and then dwFlags.
[<Struct>]
type internal ShortcutFeature = { Get: uint32; Set: uint32; Size: int }

/// The operating system side of the guard; tests supply a fake.
type internal ShortcutPlatform = {
  /// Reads a feature's struct; <c>ValueNone</c> when the system refuses.
  Read: ShortcutFeature -> byte[] voption
  /// Writes a feature's struct for this session only.
  Write: ShortcutFeature -> byte[] -> unit
  /// True when this process owns the foreground window.
  OwnsForeground: unit -> bool
}

module internal ShortcutFeature =
  /// SPI_GETSTICKYKEYS / SPI_SETSTICKYKEYS, STICKYKEYS.
  val stickyKeys: ShortcutFeature
  /// SPI_GETFILTERKEYS / SPI_SETFILTERKEYS, FILTERKEYS.
  val filterKeys: ShortcutFeature
  /// SPI_GETTOGGLEKEYS / SPI_SETTOGGLEKEYS, TOGGLEKEYS.
  val toggleKeys: ShortcutFeature
  val all: ShortcutFeature array

  /// The feature is on (SKF_STICKYKEYSON, FKF_FILTERKEYSON, TKF_TOGGLEKEYSON).
  [<Literal>]
  val FeatureOn: int = 0x1

  /// The shortcut is active and asks for confirmation (the *_HOTKEYACTIVE and
  /// *_CONFIRMHOTKEY flags).
  [<Literal>]
  val HotkeyFlags: int = 0xC

  /// The dwFlags field of a feature's struct.
  val flags: data: byte array -> int

module internal Win32Shortcuts =
  [<DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")>]
  val private SystemParametersInfo:
    action: uint32 * param: uint32 * data: nativeint * winIni: uint32 -> bool

  [<DllImport("user32.dll")>]
  val private GetForegroundWindow: unit -> nativeint

  [<DllImport("user32.dll")>]
  val private GetWindowThreadProcessId:
    window: nativeint * processId: byref<uint32> -> uint32

  val platform: ShortcutPlatform

/// Holds the saved settings while the shortcuts are off. Focus checks run
/// every frame; reads and writes happen only when the focus changes.
type internal ShortcutGuard =
  internal new: platform: ShortcutPlatform -> ShortcutGuard
  /// True while the shortcuts are off.
  member internal IsSuppressed: bool
  /// Turns the shortcuts off. Does nothing when they are already off or the
  /// guard is closed.
  member internal Suppress: unit -> unit
  /// Puts the saved settings back. Does nothing when nothing is saved.
  member internal Restore: unit -> unit
  /// Puts the saved settings back and never turns the shortcuts off again.
  /// The process is ending: a frame that still runs on another thread must
  /// not undo the restore.
  member internal Close: unit -> unit
  /// Shortcuts off while this process owns the foreground window, back on
  /// while it does not.
  member internal Sync: unit -> unit

/// <summary>
/// Turns off the Windows accessibility shortcuts (Sticky Keys, Filter Keys,
/// Toggle Keys) while the game window has focus.
/// </summary>
/// <remarks>
/// <para>
/// Pressing Shift five times, holding right Shift for eight seconds or holding
/// Num Lock opens a Windows dialog that takes the focus from the game. Games
/// that use Shift as a game key can turn these shortcuts off. Use
/// <see cref="M:Mibo.Elmish.Program.withAccessibilityShortcutsSuppressed"/>
/// or <see cref="M:Mibo.Adaptive.AdaptiveProgram.withAccessibilityShortcutsSuppressed"/>;
/// they add the renderer from this module.
/// </para>
/// <para>
/// A feature that the player has turned on stays as it is. The saved settings
/// come back when the game window goes to the background, when the host
/// disposes its renderers, and when the process exits. The change is never
/// written to the user profile, so a killed process leaves it only until the
/// next sign-in. On other operating systems the renderer does nothing.
/// </para>
/// </remarks>
module AccessibilityShortcuts =
  /// A renderer that drives the given guard: Draw syncs it, Dispose restores.
  val internal rendererWith: guard: ShortcutGuard -> IRenderer<'Model>
  /// <summary>
  /// A renderer that draws nothing. Each frame it turns the shortcuts off
  /// while this process owns the foreground window, and back on while it does
  /// not. Disposing it restores the saved settings.
  /// </summary>
  /// <remarks>
  /// The raylib hosts dispose their renderers when the loop ends, and the
  /// MonoGame hosts when the game is disposed. When neither happens, a
  /// process exit or an unhandled exception restores the settings. On other
  /// operating systems the renderer does nothing.
  /// </remarks>
  val renderer: unit -> IRenderer<'Model>
