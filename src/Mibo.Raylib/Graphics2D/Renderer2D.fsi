namespace Mibo.Elmish.Graphics2D

open System
open System.Numerics
open Raylib_cs
open Mibo.Elmish
open Mibo.Elmish.Graphics2D.Lighting

/// <summary>Configuration for the <see cref="T:Mibo.Elmish.Graphics2D.Renderer2D`1"/>.</summary>
[<NoComparison>]
[<Struct>]
type Renderer2DConfig = {

  /// <summary>
  /// Background clear color applied before rendering commands.
  /// <see cref="F:Microsoft.FSharp.Core.ValueOption`1.ValueNone"/> skips clearing entirely,
  /// which is useful when composing multiple renderers (e.g., 2D overlay on 3D scene).
  /// <see cref="F:Microsoft.FSharp.Core.ValueOption`1.ValueSome"/> clears with the specified color.
  /// </summary>
  ClearColor: Color voption
}

/// <summary>Convenience values and functions for <see cref="T:Mibo.Elmish.Graphics2D.Renderer2DConfig"/>.</summary>
module Renderer2DConfig =
  /// <summary>
  /// Default configuration: black clear color. Post-processing is driven by
  /// <c>Command2D.PostProcess</c> emitted from the view, not configured here.
  /// </summary>
  val defaults: Renderer2DConfig
  /// <summary>
  /// Configuration that skips clearing the background.
  /// Use when this renderer composites on top of another renderer's output.
  /// </summary>
  val noClear: Renderer2DConfig

/// <summary>
/// A deferred 2D renderer that sorts commands by layer and executes them
/// via pattern matching on <see cref="T:Mibo.Elmish.Graphics2D.Command2D"/>.
/// </summary>
/// <remarks>
/// <para>
/// Commands are accumulated each frame via the <c>view</c> function into a
/// <see cref="T:Mibo.Elmish.Graphics2D.RenderBuffer2D"/>, sorted by layer, then executed
/// in order. raylib handles internal draw-call batching automatically.
/// </para>
/// <para>
/// When the view emits <c>Command2D.PostProcess</c> actions, the scene renders to a
/// <see cref="T:Raylib_cs.RenderTexture2D"/> and each action runs in order, chaining via
/// ping-pong render textures from the <see cref="T:Mibo.Elmish.Graphics2D.IRenderTargetPool"/>.
/// </para>
/// <para>
/// Register via <c>Program.withRenderer</c>:
/// <code lang="fsharp">
/// Program.mkProgram init update view
/// |> Program.withRenderer(fun () -> Renderer2D.create view)
/// </code>
/// </para>
/// </remarks>
/// <typeparam name="Model">The application model type, passed to the view function.</typeparam>
type Renderer2D<'Model> =
  new:
    [<InlineIfLambda>] view: (GameContext -> 'Model -> RenderBuffer2D -> unit) *
    config: Renderer2DConfig ->
      Renderer2D<'Model>

  interface IRenderer<'Model>
  interface IDisposable

/// <summary>Convenience constructors for <see cref="T:Mibo.Elmish.Graphics2D.Renderer2D`1"/>.</summary>
module Renderer2D =
  /// <summary>
  /// Creates a renderer with default configuration (black clear color). Post-processing
  /// is driven by <c>Command2D.PostProcess</c> emitted from the view.
  /// </summary>
  /// <param name="view">
  /// The view function that populates the render buffer each frame.
  /// Receives the game context, current model, and a mutable buffer.
  /// </param>
  val create:
    view: (GameContext -> 'Model -> RenderBuffer2D -> unit) -> IRenderer<'Model>

  /// <summary>
  /// Creates a renderer with custom configuration.
  /// </summary>
  /// <param name="config">The renderer configuration.</param>
  /// <param name="view">
  /// The view function that populates the render buffer each frame.
  /// Receives the game context, current model, and a mutable buffer.
  /// </param>
  val createWith:
    config: Renderer2DConfig ->
    view: (GameContext -> 'Model -> RenderBuffer2D -> unit) ->
      IRenderer<'Model>
