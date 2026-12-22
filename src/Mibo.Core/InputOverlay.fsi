namespace Mibo.Input

open System

/// <summary>
/// One synthetic input operation for <see cref="T:Mibo.Input.InputOverlay"/>.
/// </summary>
/// <remarks>
/// <para>
/// Operations run in FIFO order on the next <c>Poll</c>. They change only
/// synthetic state and never change hardware state.
/// </para>
/// <para>
/// Struct union labels must be unique when their payload types differ. Click
/// coordinates use <c>clickX</c> and <c>clickY</c>. Gamepad button fields use
/// <c>gamepadButton</c>.
/// </para>
/// </remarks>
[<NoComparison>]
[<Struct>]
type internal InputOverlayOp =
  /// <summary>
  /// Holds a key. A later hold for the same key cancels its pending tap release.
  /// </summary>
  | KeyDown of key: KeyCode
  /// <summary>
  /// Releases a synthetically held key and cancels its pending tap release.
  /// </summary>
  | KeyUp of key: KeyCode
  /// <summary>
  /// Presses a key that is not synthetically held and releases it on the next
  /// <c>Poll</c>.
  /// </summary>
  | KeyTap of key: KeyCode
  /// <summary>Moves the synthetic mouse position and emits a move delta.</summary>
  | MouseMove of x: float32 * y: float32
  /// <summary>Moves the synthetic mouse position by a relative delta and emits that delta.</summary>
  | MouseMoveDelta of dx: float32 * dy: float32
  /// <summary>
  /// Holds a mouse button. A later hold for the same button cancels its pending
  /// click release.
  /// </summary>
  | MouseDown of button: MouseButtonCode
  /// <summary>
  /// Releases a synthetically held mouse button and cancels its pending click
  /// release.
  /// </summary>
  | MouseUp of button: MouseButtonCode
  /// <summary>
  /// Moves to the given coordinates, then presses a mouse button that is not
  /// synthetically held and releases it on the next <c>Poll</c>.
  /// </summary>
  /// <remarks>
  /// <c>ValueSome</c> sets a coordinate. <c>ValueNone</c> keeps the current
  /// coordinate. If both are <c>ValueNone</c>, the press uses the current
  /// synthetic position.
  /// </remarks>
  | MouseClick of
    button: MouseButtonCode *
    clickX: float32 voption *
    clickY: float32 voption
  /// <summary>Emits a scroll delta at the current synthetic mouse position.</summary>
  /// <remarks>
  /// Hosts may scale synthetic notch units to match backend hardware scroll units.
  /// </remarks>
  | MouseScroll of deltaX: float32 * deltaY: float32
  /// <summary>
  /// Holds a gamepad button in slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadDown of slot: int * gamepadButton: GamepadButtonCode
  /// <summary>
  /// Releases a gamepad button in slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadUp of slot: int * gamepadButton: GamepadButtonCode
  /// <summary>
  /// Replaces the synthetic analog state for slot 0..3. Other slots are ignored.
  /// </summary>
  | GamepadAxis of slot: int * analog: GamepadAnalog
  /// <summary>
  /// Releases all synthetic keys, mouse buttons, and gamepad buttons. It also
  /// zeroes all synthetic analog state and clears pending tap and click releases.
  /// </summary>
  | ReleaseAll

/// <summary>
/// Adds a bounded queue of synthetic input operations to an
/// <see cref="T:Mibo.Input.IInput"/>.
/// </summary>
/// <remarks>
/// <para>
/// <c>Poll</c> first polls the inner input source. It then applies pending tap
/// and click releases from the previous poll. Finally, it drains queued
/// operations in FIFO order. Synthetic deltas use the same observable streams
/// as hardware deltas. Held queries return the inner held state or the
/// synthetic held state. Delta streams stay per-source: subscribers can see
/// hardware and synthetic deltas in the same poll.
/// </para>
/// <para>
/// Synthetic state changes trigger a delta once per changed state. Tap and
/// click releases occur at the start of the next <c>Poll</c>.
/// </para>
/// <para>
/// A poll applies all pending key tap releases as one <c>KeyboardDelta</c> and
/// all pending mouse click releases as one <c>MouseDelta</c>. <c>ReleaseAll</c>
/// emits one keyboard delta, one mouse delta, and at most one gamepad delta per
/// slot. A mouse click with coordinates emits a move delta before its press
/// delta.
/// </para>
/// </remarks>
type internal InputOverlay =
  inherit IInput
  inherit IDisposable

  /// <summary>Reserves space and enqueues a batch, or rejects the whole batch.</summary>
  /// <param name="ops">Operations to enqueue.</param>
  /// <returns>
  /// <c>true</c> when all operations were enqueued. <c>false</c> when the batch
  /// is null, empty, too large for the available space, or the overlay is
  /// disposed.
  /// </returns>
  /// <remarks>
  /// The queue uses FIFO order. A failed call changes no queue state.
  /// </remarks>
  abstract TryEnqueue: ops: InputOverlayOp[] -> bool

  /// <summary>
  /// Number of reserved operations that no <c>Poll</c> has dequeued yet.
  /// </summary>
  abstract PendingCount: int

  /// <summary>Effective maximum pending operation count after normalization.</summary>
  abstract MaxPendingInputs: int

/// <summary>Provides a bounded synthetic overlay over an input source.</summary>
module internal InputOverlay =
  /// <summary>Creates an overlay over an input source with a scroll scale of <c>1.0f</c>.</summary>
  /// <param name="inner">The input source to wrap.</param>
  /// <param name="maxPending">
  /// Maximum pending operation count. Values less than or equal to zero become 1.
  /// </param>
  val create: inner: IInput * maxPending: int -> InputOverlay

  /// <summary>Creates an overlay over an input source with a backend scroll multiplier.</summary>
  /// <param name="inner">The input source to wrap.</param>
  /// <param name="maxPending">
  /// Maximum pending operation count. Values less than or equal to zero become 1.
  /// </param>
  /// <param name="scrollScale">
  /// Multiplier applied to synthetic <c>MouseScroll</c> deltas (for example,
  /// <c>120.0f</c> on MonoGame so one synthetic notch matches hardware units).
  /// Non-finite values or values less than or equal to zero become <c>1.0f</c>.
  /// </param>
  val createWithScrollScale:
    inner: IInput * maxPending: int * scrollScale: float32 -> InputOverlay
