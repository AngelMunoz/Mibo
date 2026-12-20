namespace Mibo.Adaptive

open System
open System.Buffers
open System.Collections.Generic
open System.Text.Json.Serialization
open System.Diagnostics
open System.Threading
open System.Threading.Tasks

/// <summary>
/// Base interface for all adaptive objects. Provides version tracking for change detection.
/// </summary>
/// <remarks>
/// The version number increases each time the object's value changes.
/// Used by dependent nodes to detect when recomputation is needed.
/// </remarks>
type IAdaptiveObject =
  /// <summary>Gets the current version number. Increases when the value changes.</summary>
  abstract member Version: int64

/// Internal: implemented by nodes whose public <c>Version</c> inflates
/// while dirty (the dirty indicator, "version + 1"). Dependency snapshots
/// record <c>CommittedVersion</c> instead: capturing an inflated reading
/// makes later version comparisons equal and skips real upstream changes.
type internal ICommittedVersion =
  abstract member CommittedVersion: int64

/// <summary>
/// An adaptive value that automatically tracks dependencies and recomputes when inputs change.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// <para>
/// Adaptive values form a dependency graph. When you read a value via <c>GetValue()</c>,
/// the system checks if any dependencies have changed and recomputes if necessary.
/// </para>
/// <para>
/// <strong>Threading:</strong> every thread owns its ambient graph, created
/// lazily on first use. A node belongs to the graph of the thread that
/// created it; all reads and writes on that node must run on that thread.
/// Cross-thread changes must be posted to the owner thread (the post
/// machinery), never applied directly. In debug builds a direct operation on
/// another thread's node throws.
/// </para>
/// </remarks>
type IAdaptiveValue<'T> =
  inherit IAdaptiveObject
  /// <summary>
  /// Gets the current value, recomputing if any dependencies have changed.
  /// </summary>
  /// <returns>The current computed value.</returns>
  abstract member GetValue: unit -> 'T

/// <summary>An abbreviation for <see cref="IAdaptiveValue&lt;'T&gt;"/> (FDA <c>aval&lt;'T&gt;</c> parity).</summary>
type aval<'T> = IAdaptiveValue<'T>

/// <summary>
/// A unit of deferred work applied at transaction commit.
/// </summary>
type ICommit =
  /// <summary>Applies the deferred work.</summary>
  abstract member Commit: unit -> unit
  /// <summary>Discards the deferred work after a transaction rollback.</summary>
  abstract member Abort: unit -> unit

/// <summary>
/// Internal. Reusable buffer of commit actions for one graph context.
/// </summary>
type internal TransactionBuffer =
  internal new: unit -> TransactionBuffer
  member internal Reset: unit -> unit
  member internal Enqueue: action: ICommit -> unit
  member internal Commit: unit -> unit
  member internal Abort: unit -> unit

/// <summary>
/// Internal. Re-entrant dependency collector with stack frames.
/// One instance lives on each graph context.
/// </summary>
type internal DependencyCollector =
  internal new: unit -> DependencyCollector
  member internal Reset: unit -> unit
  member internal FrameDepth: int
  member internal Add: dep: IAdaptiveObject * version: int64 -> unit
  member internal PushFrame: unit -> unit
  member internal PopFrame: unit -> int
  /// Clear the whole buffer. Called when the outermost evaluation ends:
  /// the collector lives on the ambient graph context of the thread, so
  /// without this the deepest evaluation's objects stay reachable through
  /// the thread-static root until a deeper evaluation overwrites the slots.
  member internal Clear: unit -> unit

  /// Get the current frame's deps (depBuffer, versionBuffer, start, length)
  /// Returns struct tuple to avoid heap allocation
  member internal CurrentFrame:
    unit -> struct (IAdaptiveObject array * int64 array * int * int)

/// <summary>
/// Internal. Source of a posted change: applies the pending posted value.
/// </summary>
type internal IPostSource =
  abstract member ApplyPosted: unit -> unit

/// <summary>
/// Internal. A slot of the bounded post ring. Carries a sequence number for
/// synchronization between producers and the consumer.
/// </summary>
type internal PostSlot =
  internal new: unit -> PostSlot

  [<DefaultValue>]
  val mutable Seq: int

  [<DefaultValue>]
  val mutable Item: obj

/// <summary>
/// Internal. Bounded multi-producer, single-consumer ring buffer for cross-thread
/// posts. Preallocated. Each slot carries a sequence number; producers and the
/// consumer synchronize through it. The Interlocked/Volatile use in the core is
/// confined to the explicit handoff structure (PLAN.md §7.3): this ring and the
/// per-node posted-op rings of the changeable collections (Changeable.fs).
/// </summary>
type internal PostRing =
  internal new: capacity: int -> PostRing
  /// Enqueue one item. Spins until a slot is free. Called by foreign threads.
  member internal Enqueue: item: obj -> unit
  /// Dequeue one item, or none when empty. Called by the owner thread only.
  /// Returns a struct voption: no allocation.
  member internal TryDequeue: unit -> obj voption
  /// True when the queue is definitely empty. A post that lands after this check
  /// is simply applied by a later pump.
  member internal IsEmpty: bool

/// <summary>
/// Internal. Holds all mutable runtime state of one adaptive graph.
/// </summary>
/// <remarks>
/// Every thread owns its ambient graph, created lazily on first use. A graph
/// is confined to its creating thread: every operation must run on that
/// thread. The core contains no locks; the Interlocked/Volatile use is
/// confined to the explicit handoff structure (the post rings). In debug
/// builds an access from a foreign thread throws.
/// </remarks>
[<AllowNullLiteral>]
type internal GraphContext =
  internal new: unit -> GraphContext

  // The ambient graph of the calling thread. A thread-local pointer only:
  // all mutable state lives on the context object. Created lazily on first
  // use, so a thread that never touches the library allocates nothing.
  [<ThreadStatic>]
  [<DefaultValue>]
  static val mutable private currentContext: GraphContext

  /// The ambient graph of the calling thread, created lazily on first use.
  static member internal Current: GraphContext
  /// Legacy internal name for <see cref="Current"/>: the ambient graph of
  /// the calling thread. Retained for the derived-node call sites, which
  /// legitimately resolve the ambient: every legal operation on a node runs
  /// on its creating thread, whose ambient graph is the node's graph (the
  /// debug owner check enforces this).
  static member internal Default: GraphContext
  member internal WriteGeneration: int64
  member internal Collector: DependencyCollector
  /// Add a dependency with its current committed version (explicit context:
  /// the scalar node hot paths pass their captured graph, avoiding the
  /// ambient resolution).
  member internal AddDependency: dep: IAdaptiveObject * version: int64 -> unit
  /// Claim the graph for the current operation. Throws in debug builds when
  /// the calling thread is not the thread that created this graph, or when
  /// another thread is inside a graph operation. Pair every call with
  /// ReleaseOwner. On the outermost claim, pending posts are drained
  /// automatically (auto-pump): they apply as one batch before the
  /// operation runs.
  member internal ClaimOwner: unit -> unit
  /// Release one claim of ClaimOwner at the end of an operation. A release
  /// past zero is a no-op: it happens when ClaimOwner unwound its own claim
  /// before rethrowing a drain failure (the caller's finally still runs).
  member internal ReleaseOwner: unit -> unit
  member internal EnterEvaluation: unit -> unit
  member internal ExitEvaluation: unit -> unit
  member internal CollectorActive: bool with get, set
  member internal TxBuffer: TransactionBuffer
  member internal TxActive: bool with get, set
  /// Record one applied write: advances the write generation, which
  /// invalidates every write-generation-keyed dirty cache in this graph.
  /// Called by every write path (scalar writes, collection source writes,
  /// and write-time journal appends of the collection sink machinery).
  member internal BumpWriteGeneration: unit -> unit
  member internal PostRing: PostRing
  /// Apply all pending posts now. Draining is automatic at the start of every
  /// graph operation, so this is optional: use it to choose an explicit batch
  /// boundary (for example, once per frame). No-op when nothing is pending.
  member internal Pump: unit -> unit

module internal AdaptiveRuntime =
  val inline getWriteGeneration: ctx: GraphContext -> int64
  val inline enterEvaluation: ctx: GraphContext -> unit
  val inline exitEvaluation: ctx: GraphContext -> unit
  /// Add a dependency with its current committed version. Resolves the
  /// ambient graph (one ThreadStatic read per call); used by the collection
  /// nodes, whose read paths are dominated by delta machinery. The scalar
  /// node hot paths use the explicit-context member
  /// <see cref="GraphContext.AddDependency"/> instead.
  val inline addDependency: dep: IAdaptiveObject -> version: int64 -> unit

  /// Collect dependencies during evaluation. Returns struct tuple to avoid heap allocation.
  val inline collect:
    ctx: GraphContext ->
    f: (unit -> 'T) ->
      struct ('T * IAdaptiveObject array * int64 array * int * int)

/// <summary>
/// Applies changes posted from foreign threads.
/// </summary>
/// <remarks>
/// <para>
/// Each thread owns its ambient graph (created lazily on first use); the
/// owner thread of a graph is the thread that created it. All reads and
/// writes happen there. Foreign threads may only call <c>Post</c> on
/// changeable values (or the collection post functions); the post lands in
/// the node's own graph ring. Pending posts are applied automatically at the
/// start of the next graph operation on the owner thread, as one batch with
/// one notification delivery. No pump call is required.
/// </para>
/// <para>
/// Every posted source is applied at most once per batch, with the last posted value
/// winning. The source equality check still applies, so posting an equal value does
/// not mark. <c>Posting.pump()</c> forces application at a chosen boundary and is
/// cheap when the queue is empty; it allocates nothing.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // worker thread
/// cval.Post(health - 1)
/// // owner thread: the next read applies the post automatically
/// let h = AVal.getValue health
/// </code>
/// </example>
module Posting =
  /// <summary>
  /// Applies all pending posted changes now. Optional: pending posts are applied
  /// automatically at the next graph operation. Use this to choose an explicit
  /// batch boundary (for example, once per frame).
  /// </summary>
  /// <remarks>
  /// Must be called on the owner thread.
  /// </remarks>
  val pump: unit -> unit

module Transaction =
  /// <summary>
  /// Runs a function as a transaction. Writes inside the transaction are deferred
  /// and applied at commit. Nested calls join the running transaction.
  /// Reads inside a transaction see the pre-transaction values.
  /// </summary>
  /// <example>
  /// <code>
  /// Transaction.run (fun () ->
  ///     a.Set(1)
  ///     b.Set(2)) |> ignore
  /// </code>
  /// </example>
  val run: f: (unit -> 'T) -> 'T

type ConstantValue<'T> =
  new: value: 'T -> ConstantValue<'T>
  interface IAdaptiveValue<'T>

type LazyConstantValue<'T> =
  new: [<InlineIfLambda>] create: (unit -> 'T) -> LazyConstantValue<'T>
  interface IAdaptiveValue<'T>

type AdaptiveNode<'T> =
  new: [<InlineIfLambda>] compute: (unit -> 'T) -> AdaptiveNode<'T>
  interface IAdaptiveValue<'T>
  interface ICommittedVersion

[<JsonConverter(typeof<ChangeableConverterFactory>)>]
type ChangeableValue<'T> =
  new: initial: 'T -> ChangeableValue<'T>
  member internal Apply: newValue: 'T -> unit
  member internal ApplyPending: unit -> unit
  member internal AbortPending: unit -> unit
  /// <summary>
  /// Posts a new value from any thread. The value is applied automatically at the
  /// next graph operation on the owner thread — no pump call is needed. Several
  /// posts to this source before the application collapse to the last value. The
  /// source equality check applies at application, so posting an equal value does
  /// not mark. Allocates nothing.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Post is the only operation a foreign thread may call on a graph. It never
  /// touches graph state: it writes the typed pending field and, if the source is
  /// not queued yet, pushes the source onto the bounded post ring. If the ring is
  /// full, Post waits (spin with yield backoff) until the owner drains it; items
  /// are never dropped.
  /// </para>
  /// <para>
  /// The pending value crosses threads as a plain (non-atomic) write. 'T must be
  /// a reference type or a struct no larger than a machine word: larger structs
  /// can tear (the owner may apply a value mixed from two posts).
  /// </para>
  /// </remarks>
  /// <example>
  /// <code>
  /// // worker thread
  /// health.Post(healthValue - 1)
  /// // owner thread: the next read applies the post automatically
  /// let h = AVal.getValue health
  /// </code>
  /// </example>
  member Post: newValue: 'T -> unit
  /// Apply the pending posted value on the owner thread (called from Pump).
  member internal ApplyPostedValue: unit -> unit
  member Set: newValue: 'T -> unit
  /// <summary>
  /// Gets or sets the current value (FDA <c>cval.Value</c> parity). The setter
  /// routes through <see cref="Set"/>: inside a transaction the write is
  /// deferred to commit. The getter returns the raw current value; it does not
  /// register a dependency (use <see cref="GetValue"/> for that).
  /// </summary>
  member Value: 'T with get, set
  /// <summary>
  /// Gets the current value and registers a dependency for the calling
  /// computation (FDA <c>cval.GetValue</c> parity; no token here).
  /// </summary>
  member GetValue: unit -> 'T
  /// <summary>
  /// Sets the current value and returns whether the value changed (FDA
  /// <c>cval.UpdateTo</c> parity). Inside an active transaction with a pending
  /// write, compares against the pending value instead of the committed value.
  /// A write with an equal value returns <c>false</c> and marks nothing.
  /// </summary>
  member UpdateTo: newValue: 'T -> bool
  interface IAdaptiveValue<'T>
  interface ICommit
  interface IPostSource

type MapNNode<'T, 'U> =
  new:
    deps: IAdaptiveValue<'T> array *
    [<InlineIfLambda>] compute: ('T array -> 'U) ->
      MapNNode<'T, 'U>

  interface IAdaptiveValue<'U>
  interface ICommittedVersion

/// <summary>
/// Specialized adaptive node that reduces N dependencies using a binary operation.
/// Optimized for aggregation patterns like sum, product, min, max.
/// </summary>
/// <typeparam name="T">Type of each dependency value and the result.</typeparam>
/// <remarks>
/// <para>
/// <strong>Performance characteristics:</strong>
/// <list type="bullet">
/// <item><description>Single node instead of O(N) nodes from chained operations</description></item>
/// <item><description>No intermediate array allocation (unlike MapNNode)</description></item>
/// <item><description>3-100× faster than equivalent map2 chains for 10-500 inputs</description></item>
/// <item><description>Constant memory overhead regardless of input count</description></item>
/// </list>
/// </para>
/// <para>
/// <strong>Empty array behavior:</strong> Returns the <c>init</c> value when there are no dependencies.
/// </para>
/// <para>
/// <strong>Reduction semantics:</strong> Values are reduced left-to-right:
/// <c>reduce(reduce(reduce(init, v0), v1), v2) ...</c>
/// For associative operations (addition, multiplication), order doesn't matter.
/// </para>
/// <para>
/// <strong>Internal implementation detail:</strong> Created via <see cref="AVal.reduce"/> or <see cref="AVal.sum"/>.
/// </para>
/// </remarks>
type ReduceNode<'T> =
  new:
    deps: IAdaptiveValue<'T> array *
    init: 'T *
    [<InlineIfLambda>] reduce: ('T -> 'T -> 'T) ->
      ReduceNode<'T>

  interface IAdaptiveValue<'T>
  interface ICommittedVersion

/// <summary>An abbreviation for <see cref="ChangeableValue&lt;'T&gt;"/> (FDA <c>cval&lt;'T&gt;</c> parity).</summary>
type cval<'T> = ChangeableValue<'T>

/// <summary>
/// Core operations for creating and transforming adaptive values.
/// Adaptive values automatically track dependencies and recompute only when their inputs change.
/// </summary>
/// <remarks>
/// <para>
/// Mibo.Adaptive provides incremental computation with a pull-evaluate model.
/// A write bumps the version of its source and the write generation of its
/// graph. A read version-checks its dependencies and recomputes only when one
/// moved; the write-generation cache keeps repeated reads at the same
/// generation O(1) per node.
/// </para>
/// <para>
/// <strong>Performance Guidance:</strong>
/// <list type="bullet">
/// <item><description>Use <c>map</c>, <c>map2</c> for 1-2 dependencies (most common case)</description></item>
/// <item><description>Use <c>mapN</c>, <c>reduce</c>, <c>sum</c> for N dependencies (avoids O(N) node chains)</description></item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// Basic usage:
/// <code>
/// let x = CVal.create 1
/// let y = CVal.create 2
/// let sum = AVal.map2 (+) (CVal.value x) (CVal.value y)
/// printfn "%d" (AVal.getValue sum)  // 3
/// x.Set(10)
/// printfn "%d" (AVal.getValue sum)  // 12
/// </code>
/// </example>
module AVal =
  /// <summary>
  /// An adaptive value whose content is supplied by an external snapshot
  /// function, re-read only when invalidated via the handle returned by
  /// <see cref="AVal.ofExternal"/> (FDA <c>AVal.ofExternal</c> parity,
  /// MAPA-DESIGN §1.1). Not invalidated → reads are O(1): no re-read, no
  /// comparison, no allocation. The invalidate handle is O(1) to call and
  /// thread-safe (a foreign-thread call posts to the owner context, the
  /// <c>cval.Post</c> pattern); the re-read happens on the next read on the
  /// owner thread.
  /// </summary>
  type ExternalValueNode<'T when 'T: equality> =
    new: [<InlineIfLambda>] read: (unit -> 'T) -> ExternalValueNode<'T>
    /// <summary>
    /// The invalidate handle implementation (returned by
    /// <see cref="AVal.ofExternal"/>). Call this when the external source
    /// changed; the re-read happens on the next read. Not for direct use.
    /// </summary>
    member Invalidate: unit -> unit
    interface IPostSource
    interface IAdaptiveValue<'T>

  /// <summary>
  /// Creates an adaptive value from an external snapshot function and an
  /// invalidate handle (FDA <c>AVal.ofExternal</c> parity, MAPA-DESIGN §1.1).
  /// The read function runs at most once per invalidate, on the next read;
  /// when not invalidated, reads are O(1) and allocate nothing. The handle
  /// is O(1) to call and thread-safe (a foreign-thread call is posted to the
  /// owner context and applied at the next graph operation).
  /// </summary>
  /// <example>
  /// <code>
  /// let mutable current = 0
  /// let value, invalidate = AVal.ofExternal (fun () -> current)
  /// current &lt;- 42
  /// invalidate ()
  /// printfn "%d" (AVal.getValue value)  // 42
  /// </code>
  /// </example>
  val inline ofExternal:
    [<InlineIfLambda>] read: (unit -> 'T) -> aval<'T> * (unit -> unit)
      when 'T: equality

  /// <summary>
  /// Creates a constant adaptive value that never changes.
  /// </summary>
  /// <param name="value">The constant value.</param>
  /// <returns>An adaptive value that always returns the given value.</returns>
  /// <remarks>
  /// Constant values have zero overhead - they never recompute and don't track dependencies.
  /// Use this for values that are known at creation time and will never change.
  /// </remarks>
  /// <example>
  /// <code>
  /// let pi = AVal.constant 3.14159
  /// let doubled = AVal.map (fun x -> x * 2.0) pi
  /// </code>
  /// </example>
  val inline constant: value: 'T -> aval<'T>
  /// <summary>
  /// Creates a constant adaptive value using the given create function (FDA
  /// <c>AVal.delay</c> parity). The function runs at most once, on the first
  /// read; later reads return the cached value.
  /// </summary>
  /// <example>
  /// <code>
  /// let v = AVal.delay (fun () -> expensiveComputation ())
  /// </code>
  /// </example>
  val inline delay: [<InlineIfLambda>] create: (unit -> 'T) -> aval<'T>
  /// <summary>
  /// Creates a changeable value initially holding the given value (FDA
  /// <c>AVal.init</c> parity; the same as <c>CVal.create</c>).
  /// </summary>
  val inline init: value: 'T -> cval<'T>

  /// <summary>
  /// Transforms an adaptive value using a mapping function.
  /// </summary>
  /// <param name="f">The function to apply to the value.</param>
  /// <param name="value">The source adaptive value.</param>
  /// <returns>A new adaptive value that applies the function to the source.</returns>
  /// <remarks>
  /// The function is called lazily - only when the result is read and the source has changed.
  /// The result is cached until the source changes.
  /// </remarks>
  /// <example>
  /// <code>
  /// let celsius = CVal.create 20.0
  /// let fahrenheit = AVal.map (fun c -> c * 9.0/5.0 + 32.0) (CVal.value celsius)
  /// </code>
  /// </example>
  val inline map:
    [<InlineIfLambda>] f: ('T -> 'U) -> value: aval<'T> -> aval<'U>

  /// <summary>
  /// Combines two adaptive values using a mapping function.
  /// </summary>
  /// <param name="f">The function to combine the two values.</param>
  /// <param name="left">The first adaptive value.</param>
  /// <param name="right">The second adaptive value.</param>
  /// <returns>A new adaptive value that combines both inputs.</returns>
  /// <remarks>
  /// Recomputes only when either input changes. Both inputs are read in a single evaluation.
  /// </remarks>
  /// <example>
  /// <code>
  /// let width = CVal.create 10.0
  /// let height = CVal.create 20.0
  /// let area = AVal.map2 (*) (CVal.value width) (CVal.value height)
  /// </code>
  /// </example>
  val inline map2:
    [<InlineIfLambda>] f: ('T -> 'U -> 'V) ->
    left: aval<'T> ->
    right: aval<'U> ->
      aval<'V>

  /// <summary>
  /// Combines three adaptive values using a mapping function.
  /// Recomputes only when one of the three inputs changes.
  /// </summary>
  /// <param name="f">The function to combine the three values.</param>
  /// <param name="a">The first adaptive value.</param>
  /// <param name="b">The second adaptive value.</param>
  /// <param name="c">The third adaptive value.</param>
  /// <returns>A new adaptive value that combines all three inputs.</returns>
  /// <example>
  /// <code>
  /// let r = CVal.create 255
  /// let g = CVal.create 128
  /// let b = CVal.create 64
  /// let color = AVal.map3 (fun r g b -> sprintf "#%02X%02X%02X" r g b)
  ///                       (CVal.value r) (CVal.value g) (CVal.value b)
  /// </code>
  /// </example>
  val inline map3:
    [<InlineIfLambda>] f: ('A -> 'B -> 'C -> 'T) ->
    a: aval<'A> ->
    b: aval<'B> ->
    c: aval<'C> ->
      aval<'T>

  /// <summary>
  /// Combines four adaptive values using a mapping function.
  /// Recomputes only when one of the four inputs changes.
  /// </summary>
  /// <param name="f">The function to combine the four values.</param>
  /// <param name="a">The first adaptive value.</param>
  /// <param name="b">The second adaptive value.</param>
  /// <param name="c">The third adaptive value.</param>
  /// <param name="d">The fourth adaptive value.</param>
  /// <returns>A new adaptive value that combines all four inputs.</returns>
  /// <example>
  /// <code>
  /// let x = CVal.create 0.0
  /// let y = CVal.create 0.0
  /// let width = CVal.create 100.0
  /// let height = CVal.create 50.0
  /// let rect = AVal.map4 (fun x y w h -> { X = x; Y = y; Width = w; Height = h })
  ///                      (CVal.value x) (CVal.value y) (CVal.value width) (CVal.value height)
  /// </code>
  /// </example>
  val inline map4:
    [<InlineIfLambda>] f: ('A -> 'B -> 'C -> 'D -> 'T) ->
    a: aval<'A> ->
    b: aval<'B> ->
    c: aval<'C> ->
    d: aval<'D> ->
      aval<'T>

  /// <summary>
  /// Combines N adaptive values of the same type using a function that receives all values as an array.
  /// Optimized for wide fan-in patterns where many inputs feed into a single computation.
  /// </summary>
  /// <param name="compute">A function that receives an array of all current values and produces the result.</param>
  /// <param name="deps">An array of adaptive values to combine.</param>
  /// <returns>A new adaptive value that combines all inputs.</returns>
  /// <remarks>
  /// <para>
  /// <strong>When to use:</strong> Use <c>mapN</c> when you need to combine 5+ values of the same type,
  /// or when you need access to all values as an array (e.g., for aggregation, filtering).
  /// </para>
  /// <para>
  /// <strong>Performance:</strong> Uses a single node instead of O(N) nodes from chained <c>map2</c> calls.
  /// This provides 3-100× speedup for wide fan-in patterns (10-500 inputs).
  /// Memory usage is constant regardless of input count.
  /// </para>
  /// <para>
  /// <strong>Note:</strong> The array passed to the compute function is reused by the node and is valid only
  /// during the call. Do not retain it. If you only need a reduction (sum, min, max, etc.), prefer
  /// <see cref="reduce"/> for better performance.
  /// </para>
  /// </remarks>
  /// <example>
  /// <code>
  /// // Combine 10 sensor readings into their average
  /// let sensors = Array.init 10 (fun i -> CVal.create (float i))
  /// let deps = sensors |> Array.map (fun s -> CVal.value s :> IAdaptiveValue&lt;float&gt;)
  /// let average = AVal.mapN (fun values -> Array.average values) deps
  /// </code>
  /// </example>
  val inline mapN:
    [<InlineIfLambda>] compute: ('T array -> 'U) ->
    deps: aval<'T> array ->
      aval<'U>

  /// <summary>
  /// Reduces N adaptive values using a binary operation and initial value.
  /// Optimized for wide fan-in aggregation patterns (sum, product, min, max, etc.).
  /// </summary>
  /// <param name="init">The initial/identity value for the reduction (e.g., 0 for sum, 1 for product).</param>
  /// <param name="reduce">A binary function to combine values (must be associative for correct results).</param>
  /// <param name="deps">An array of adaptive values to reduce.</param>
  /// <returns>A new adaptive value containing the reduction result.</returns>
  /// <remarks>
  /// <para>
  /// <strong>When to use:</strong> Use <c>reduce</c> for aggregations like sum, product, min, max,
  /// string concatenation, or any fold-like operation over adaptive values.
  /// </para>
  /// <para>
  /// <strong>Performance:</strong> More efficient than <c>mapN</c> for reductions because it doesn't
  /// allocate an intermediate array. Uses a single node instead of O(N) nodes from chained <c>map2</c>.
  /// Provides 3-100× speedup for wide fan-in patterns.
  /// </para>
  /// <para>
  /// <strong>Empty array behavior:</strong> Returns the <paramref name="init"/> value when <paramref name="deps"/> is empty.
  /// </para>
  /// </remarks>
  /// <example>
  /// <code>
  /// // Sum of prices
  /// let prices = [| CVal.create 10.0; CVal.create 20.0; CVal.create 15.0 |]
  /// let deps = prices |> Array.map (fun p -> CVal.value p :> IAdaptiveValue&lt;float&gt;)
  /// let total = AVal.reduce 0.0 (+) deps
  ///
  /// // Product
  /// let product = AVal.reduce 1.0 (*) deps
  ///
  /// // Maximum (using System.Double.MinValue as identity)
  /// let maxPrice = AVal.reduce System.Double.MinValue max deps
  /// </code>
  /// </example>
  val inline reduce:
    init: 'T ->
    [<InlineIfLambda>] reduce: ('T -> 'T -> 'T) ->
    deps: aval<'T> array ->
      aval<'T>

  /// <summary>
  /// Sums N adaptive integer values. Convenience function equivalent to <c>reduce 0 (+)</c>.
  /// </summary>
  /// <param name="deps">An array of adaptive integer values to sum.</param>
  /// <returns>A new adaptive value containing the sum.</returns>
  /// <remarks>
  /// <para>
  /// <strong>Performance:</strong> Uses a single node instead of O(N) nodes from chained additions.
  /// Provides 3-100× speedup for summing many values (10-500 inputs).
  /// </para>
  /// <para>
  /// <strong>Empty array behavior:</strong> Returns 0 when <paramref name="deps"/> is empty.
  /// </para>
  /// </remarks>
  /// <example>
  /// <code>
  /// let scores = [| CVal.create 85; CVal.create 92; CVal.create 78 |]
  /// let deps = scores |> Array.map (fun s -> CVal.value s :> IAdaptiveValue&lt;int&gt;)
  /// let totalScore = AVal.sum deps
  ///
  /// scores.[0].Set(90)
  /// printfn "Total: %d" (AVal.getValue totalScore)  // Total: 260
  /// </code>
  /// </example>
  val inline sum: deps: aval<int> array -> aval<int>

  /// <summary>
  /// Transforms an adaptive value using an async function that returns a Task.
  /// </summary>
  /// <param name="f">The async function to apply.</param>
  /// <param name="value">The source adaptive value.</param>
  /// <returns>An adaptive value containing Tasks of the result type.</returns>
  val inline mapTask:
    [<InlineIfLambda>] f: ('T -> Task<'U>) -> value: aval<'T> -> aval<Task<'U>>

  val inline mapValueTask:
    [<InlineIfLambda>] f: ('T -> ValueTask<'U>) ->
    value: aval<'T> ->
      aval<ValueTask<'U>>

  val inline bind:
    [<InlineIfLambda>] f: ('T -> aval<'U>) -> value: aval<'T> -> aval<'U>

  /// <summary>
  /// Adaptively applies the mapping to the two values and adaptively depends
  /// on the adaptive value the mapping returns (FDA <c>AVal.bind2</c> parity).
  /// When an input changes, the previously returned inner value is dropped and
  /// the mapping selects a new one.
  /// </summary>
  val inline bind2:
    [<InlineIfLambda>] f: ('T -> 'U -> aval<'V>) ->
    a: aval<'T> ->
    b: aval<'U> ->
      aval<'V>

  /// <summary>
  /// Adaptively applies the mapping to the three values and adaptively depends
  /// on the adaptive value the mapping returns (FDA <c>AVal.bind3</c> parity).
  /// </summary>
  val inline bind3:
    [<InlineIfLambda>] f: ('T -> 'U -> 'V -> aval<'W>) ->
    a: aval<'T> ->
    b: aval<'U> ->
    c: aval<'V> ->
      aval<'W>

  /// <summary>
  /// Creates a custom adaptive value using the given computation (FDA
  /// <c>AVal.custom</c> parity; deviation: FDA passes an
  /// <c>AdaptiveToken</c>, we have no token, so the computation takes unit).
  /// Callers are responsible for removing inputs that are no longer needed.
  /// </summary>
  val inline custom: [<InlineIfLambda>] compute: (unit -> 'T) -> aval<'T>

  val inline bindTask:
    [<InlineIfLambda>] f: ('T -> Task<'U>) -> value: aval<'T> -> Task<'U>

  val inline bindValueTask:
    [<InlineIfLambda>] f: ('T -> ValueTask<'U>) ->
    value: aval<'T> ->
      ValueTask<'U>

  val inline mapTaskResult:
    [<InlineIfLambda>] f: ('T -> 'U) -> value: aval<Task<'T>> -> aval<Task<'U>>

  val inline mapValueTaskResult:
    [<InlineIfLambda>] f: ('T -> 'U) ->
    value: aval<ValueTask<'T>> ->
      aval<ValueTask<'U>>

  val inline bindTaskResult:
    [<InlineIfLambda>] f: ('T -> Task<'U>) ->
    value: aval<Task<'T>> ->
      aval<Task<'U>>

  val inline bindValueTaskResult:
    [<InlineIfLambda>] f: ('T -> ValueTask<'U>) ->
    value: aval<ValueTask<'T>> ->
      aval<ValueTask<'U>>

  val inline getValue: value: aval<'T> -> 'T
  /// <summary>Evaluates the given adaptive value and returns its current value (FDA <c>AVal.force</c> parity; the same as <c>getValue</c>).</summary>
  val inline force: value: aval<'T> -> 'T
  val inline getValueTask: value: aval<'T> -> Task<'T>
  val inline getValueValueTask: value: aval<'T> -> ValueTask<'T>

module CVal =
  /// <summary>Creates a changeable value initially holding the given value.</summary>
  val inline create: value: 'T -> cval<'T>
  val inline set: value: 'T -> cval: cval<'T> -> unit
  /// <summary>
  /// Posts a new value from any thread. The value is applied automatically at the
  /// next graph operation on the owner thread. See
  /// <see cref="ChangeableValue&lt;'T&gt;.Post"/>.
  /// </summary>
  /// <example>
  /// <code>
  /// // worker thread
  /// CVal.post (health - 1) health
  /// // owner thread: the next read applies the post automatically
  /// let h = AVal.getValue health
  /// </code>
  /// </example>
  val inline post: value: 'T -> cval: cval<'T> -> unit
  /// <summary>Views the changeable value as an adaptive value.</summary>
  val inline value: cval: cval<'T> -> aval<'T>
