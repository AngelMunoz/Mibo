namespace Mibo.Elmish

open System
open Mibo.Diagnostics
open Mibo.Input

/// <summary>
/// Functions for creating and configuring Elmish game programs.
/// </summary>
/// <remarks>
/// A program defines the complete architecture of a Mibo game: initialization,
/// update logic, subscriptions, rendering, and service integration.
/// </remarks>
/// <example>
/// <code>
/// Program.mkProgram init update
/// |&gt; Program.withSubscription subscribe
/// |&gt; Program.withRenderer (fun () -&gt; Renderer2D.create view)
/// |&gt; Program.withTick Tick
/// |&gt; Program.withAssets
/// |&gt; Program.withInput
/// |&gt; RaylibGame |&gt; _.Run()
/// </code>
/// </example>
module Program =
  /// <summary>
  /// Creates a new program with the given init and update functions.
  /// </summary>
  /// <remarks>
  /// This is the starting point for building an Elmish game. The init function
  /// creates the initial model and startup commands, while update handles messages.
  /// </remarks>
  /// <param name="init">Function that receives GameContext and returns initial (Model, Cmd)</param>
  /// <param name="update">Function that receives a message and model, returns (Model, Cmd)</param>
  /// <example>
  /// <code>
  /// let init ctx = struct (initialModel, Cmd.none)
  /// let update msg model = struct (model, Cmd.none)
  /// let program = Program.mkProgram init update
  /// </code>
  /// </example>
  val mkProgram:
    init: (GameContext -> struct ('a * Cmd<'b>)) ->
    update: ('b -> 'a -> struct ('a * Cmd<'b>)) ->
      Program<'a, 'b>

  /// <summary>
  /// Creates a new program whose update function also receives the GameContext.
  /// </summary>
  /// <remarks>
  /// <c>init</c>, <c>Subscribe</c>, and the renderer callbacks already receive
  /// the GameContext; this builder completes the set for <c>update</c>. The
  /// runtime resolves services and window dimensions from it, so update code
  /// no longer needs to capture the context from <c>init</c>.
  /// </remarks>
  /// <param name="init">Function that receives GameContext and returns initial (Model, Cmd)</param>
  /// <param name="update">Function that receives the GameContext, a message, and model, returns (Model, Cmd)</param>
  /// <example>
  /// <code>
  /// let init ctx = struct (initialModel, Cmd.none)
  /// let update ctx msg model = struct (model, Cmd.none)
  /// let program = Program.mkProgramCtx init update
  /// </code>
  /// </example>
  val mkProgramCtx:
    init: (GameContext -> struct ('Model * Cmd<'Msg>)) ->
    update: (GameContext -> 'Msg -> 'Model -> struct ('Model * Cmd<'Msg>)) ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Replaces the update function with a context-aware one. The runtime calls
  /// it instead of the <c>Update</c> set by <see cref="M:Mibo.Elmish.Program.mkProgram"/>.
  /// </summary>
  val withUpdateCtx:
    update: (GameContext -> 'Msg -> 'Model -> struct ('Model * Cmd<'Msg>)) ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Configure game settings (resolution, title, framerate).
  /// </summary>
  /// <remarks>
  /// The callback receives the current GameConfig and returns a modified copy.
  /// </remarks>
  /// <example>
  /// <code>
  /// program
  /// |&gt; Program.withConfig (
  ///   GameConfig.withWidth 1920
  ///   &gt;&gt; GameConfig.withHeight 1080
  ///   &gt;&gt; GameConfig.withTitle "My Game"
  /// )
  /// </code>
  /// </example>
  val withConfig:
    configure: (GameConfig -> GameConfig) ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Adds a renderer to the program.
  /// </summary>
  /// <remarks>
  /// Renderers are called each frame to draw the current model state.
  /// Multiple renderers can be added (e.g., 2D UI on top of 3D scene).
  /// </remarks>
  /// <example>
  /// <code>
  /// program |&gt; Program.withRenderer (fun () -&gt; Renderer2D.create view)
  /// </code>
  /// </example>
  val withRenderer:
    factory: (unit -> IRenderer<'Model>) ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Turns off the Windows accessibility shortcuts (Sticky Keys, Filter Keys,
  /// Toggle Keys) while the game window has focus.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Pressing Shift five times, holding right Shift for eight seconds or
  /// holding Num Lock opens a Windows dialog that takes the focus from the
  /// game. Use this when the game uses Shift or Num Lock as a game key.
  /// </para>
  /// <para>
  /// A feature that the player has turned on stays as it is. The saved
  /// settings come back when the window goes to the background and when the
  /// game ends; they are never written to the user profile. The function adds
  /// <see cref="M:Mibo.Windowing.AccessibilityShortcuts.renderer``1"/>, a
  /// renderer that draws nothing. On other operating systems it does nothing.
  /// </para>
  /// </remarks>
  /// <example>
  /// <code>
  /// program |&gt; Program.withAccessibilityShortcutsSuppressed
  /// </code>
  /// </example>
  val withAccessibilityShortcutsSuppressed:
    program: Program<'Model, 'Msg> -> Program<'Model, 'Msg>

  /// <summary>
  /// Supplies the frame profiler the host registers and measures with.
  /// </summary>
  /// <remarks>
  /// Without it the host measures nothing. The profiler itself decides the
  /// measurement window and whether screenshots are possible; its
  /// <c>Enabled</c> property turns measurement on and off at runtime.
  /// </remarks>
  val withProfiler:
    profiler: FrameProfiler ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Enables the optional localhost agent bridge when <c>--agent</c> or
  /// <c>MIBO_AGENT=1</c> is present.
  /// </summary>
  /// <remarks>
  /// Without the flag or environment variable the host opens no socket. The
  /// caller controls Release builds by placing this call under <c>#if DEBUG</c>.
  /// </remarks>
  val withAgent: program: Program<'Model, 'Msg> -> Program<'Model, 'Msg>

  /// <summary>Enables the optional localhost agent bridge with explicit options.</summary>
  val withAgentOptions:
    options: AgentOptions ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Registers a caller-supplied serializer for <c>GET /state</c> on the
  /// localhost agent bridge.
  /// </summary>
  /// <remarks>
  /// Mibo does not bundle a serializer (for example, for F# discriminated
  /// unions). Pass any function that converts the model to text or JSON. The
  /// host calls it on the game thread only while a <c>GET /state</c> request
  /// is waiting. The response uses <c>text/plain; charset=utf-8</c> and
  /// includes <c>X-Mibo-Frame</c>. Call order relative to
  /// <see cref="M:Mibo.Elmish.Program.withAgent"/> or
  /// <see cref="M:Mibo.Elmish.Program.withAgentOptions"/> does not matter.
  /// </remarks>
  val withAgentState:
    serialize: ('Model -> string) ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>

  /// <summary>
  /// Adds a per-frame tick message to the program.
  /// </summary>
  /// <remarks>
  /// The tick function is called once per frame and can dispatch a message
  /// containing the GameTime for time-based updates.
  /// </remarks>
  /// <example>
  /// <code>
  /// type Msg = Tick of GameTime | ...
  /// program |&gt; Program.withTick Tick
  /// </code>
  /// </example>
  val withTick:
    map: (GameTime -> 'a) -> program: Program<'b, 'a> -> Program<'b, 'a>

  /// <summary>
  /// Enables a framework-managed fixed timestep simulation.
  /// </summary>
  /// <remarks>
  /// When enabled, the runtime will dispatch the mapped message zero or more times per
  /// <c>Update</c> call to advance simulation in stable increments.
  /// <para>
  /// This is complementary to <see cref="M:Mibo.Elmish.Program.withTick"/>: you can use fixed-step
  /// messages for simulation and keep <c>Tick</c> for per-frame tasks (UI, camera smoothing, etc).
  /// </para>
  /// </remarks>
  val withFixedStep:
    cfg: FixedStepConfig<'a> -> program: Program<'b, 'a> -> Program<'b, 'a>

  /// <summary>
  /// Configures how the runtime schedules messages dispatched while processing a frame.
  /// </summary>
  /// <remarks>
  /// Use <see cref="F:Mibo.Elmish.DispatchMode.Immediate"/> for maximum responsiveness (default), or
  /// <see cref="F:Mibo.Elmish.DispatchMode.FrameBounded"/> to guarantee that messages dispatched during
  /// processing are deferred to the next <c>Update</c> call.
  /// </remarks>
  val withDispatchMode:
    mode: DispatchMode -> program: Program<'a, 'b> -> Program<'a, 'b>

  /// <summary>
  /// Adds a subscription function to the program.
  /// </summary>
  /// <remarks>
  /// The subscription function is called after each model update. It should return
  /// subscriptions based on the current model state. The runtime manages subscription
  /// lifecycle automatically through SubId diffing.
  /// </remarks>
  /// <example>
  /// <code>
  /// let subscribe ctx model =
  ///     Keyboard.onPressed KeyPressed ctx
  ///
  /// program |&gt; Program.withSubscription subscribe
  /// </code>
  /// </example>
  val withSubscription:
    subscribe: (GameContext -> 'a -> Sub<'b>) ->
    program: Program<'a, 'b> ->
      Program<'a, 'b>

  /// <summary>
  /// Ensures the IAssets service is available (always true, included for API parity).
  /// </summary>
  /// <remarks>
  /// The assets service is automatically created by the runtime. Use
  /// <see cref="M:Mibo.Elmish.Program.withAssetsBasePath"/> to configure a base path.
  /// </remarks>
  val withAssets: program: Program<'Model, 'Msg> -> Program<'Model, 'Msg>

  /// <summary>
  /// Configures a base path for asset loading.
  /// </summary>
  /// <remarks>
  /// When set, all relative asset paths are resolved relative to this base path.
  /// </remarks>
  /// <example>
  /// <code>
  /// program |&gt; Program.withAssetsBasePath "assets/"
  /// </code>
  /// </example>
  val withAssetsBasePath:
    basePath: string -> program: Program<'Model, 'Msg> -> Program<'Model, 'Msg>

  /// <summary>
  /// Enables the reactive input polling service.
  /// </summary>
  /// <remarks>
  /// Registers <see cref="T:Mibo.Input.IInput"/> in the GameContext service container.
  /// Required for using Keyboard, Mouse, Touch, and Gamepad subscription modules.
  /// </remarks>
  /// <example>
  /// <code>
  /// program |&gt; Program.withInput
  ///
  /// // Then subscribe to input:
  /// Keyboard.onPressed KeyPressed ctx
  /// Mouse.onLeftClick MouseClicked ctx
  /// Gamepad.listen GamepadInput ctx
  /// </code>
  /// </example>
  val withInput: program: Program<'Model, 'Msg> -> Program<'Model, 'Msg>

  /// <summary>
  /// Appends a service-registration callback invoked by the runtime host after
  /// core services (assets, input) are registered but before <c>Init</c>.
  /// </summary>
  /// <remarks>
  /// This is the backend-neutral hook for registering extra services. Backend
  /// builder functions (e.g. raylib's <c>withInputMapper</c>) use it to register
  /// backend-specific service implementations without the Core Program builder
  /// referencing a backend factory directly.
  /// </remarks>
  val withServiceRegistration:
    register: (GameContext -> unit) ->
    program: Program<'Model, 'Msg> ->
      Program<'Model, 'Msg>
