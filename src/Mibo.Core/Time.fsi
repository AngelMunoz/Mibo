namespace Mibo.Elmish

open System

/// <summary>
/// Context for time-based information each frame.
/// </summary>
[<Struct>]
type GameTime = {
  TotalTime: TimeSpan
  ElapsedGameTime: TimeSpan
}

/// Helpers for fixed timestep simulation.
module FixedStep =
  /// <summary>
  /// Computes how many fixed steps to run and the resulting accumulator.
  /// </summary>
  /// <remarks>
  /// Returns (newAccumulator, stepsToRun, droppedTime).
  /// </remarks>
  val inline compute:
    stepSeconds: float32 ->
    maxStepsPerFrame: int ->
    maxFrameSeconds: float32 ->
    accumulatorSeconds: float32 ->
    deltaSeconds: float32 ->
      struct (float32 * int * bool)
