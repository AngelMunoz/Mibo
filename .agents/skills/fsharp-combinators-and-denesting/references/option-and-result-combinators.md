# Option and Result Combinators

Use combinator pipelines to keep `Option`, `ValueOption`, and `Result` logic flat. Treat the
`Error` track of `Result` with the same combinator discipline as the `Ok` track.

## Option (and ValueOption) combinator map

Every `FSharp.Core.Option` function below has a matching `FSharp.Core.ValueOption` counterpart for
allocation-sensitive paths.

| Goal | Combinator | Replaces |
| --- | --- | --- |
| Transform inner value | `Option.map f` | `match x with Some v -> Some (f v) \| None -> None` |
| Chain optional step | `Option.bind f` | `match x with Some v -> f v \| None -> None` |
| Enforce predicate | `Option.filter p` | `match x with Some v when p v -> Some v \| _ -> None` |
| Collapse `'a option option` | `Option.flatten` | `match x with Some (Some v) -> Some v \| _ -> None` |
| Combine 2 or 3 options | `Option.map2`, `Option.map3` | Nested `match a with Some x -> match b with Some y -> ...` |
| Combine 4+ options | `Option.apply` helper (`Option.map2 (fun f x -> f x)`) | Deep nested matches |
| Fallback option (eager) | `Option.orElse alt` | `match x with Some v -> Some v \| None -> alt` |
| Fallback option (lazy) | `Option.orElseWith thunk` | `match x with Some v -> Some v \| None -> compute ()` |
| Unwrap with default | `Option.defaultValue v` / `Option.defaultWith thunk` | `match x with Some v -> v \| None -> fallback` |
| Lift .NET null / `Nullable` | `Option.ofObj` / `Option.ofNullable` | `if isNull x then None else Some x` |
| Boolean query | `Option.exists p`, `Option.forall p`, `Option.contains v` | `match x with Some v -> p v \| None -> false` |
| Side effect on `Some` | `Option.iter f` | `match x with Some v -> f v \| None -> ()` |

### Before and after: sequential Option steps

Skip: four levels of nesting for one optional lookup.

```fsharp
let activeEmail (userOpt: User option) =
    match userOpt with
    | Some user ->
        if user.IsActive then
            match user.Email with
            | Some raw ->
                match tryTrimNonEmpty raw with
                | Some email -> email.ToLowerInvariant ()
                | None -> "noreply@example.com"
            | None -> "noreply@example.com"
        else
            "noreply@example.com"
    | None -> "noreply@example.com"
```

Use: one flat pipeline from input to boundary default.

```fsharp
let tryTrimNonEmpty (raw: string) =
    raw
    |> Option.ofObj
    |> Option.map (fun s -> s.Trim ())
    |> Option.filter (fun s -> s.Length > 0)

let activeEmail (userOpt: User option) =
    userOpt
    |> Option.filter (fun u -> u.IsActive)
    |> Option.bind (fun u -> u.Email)
    |> Option.bind tryTrimNonEmpty
    |> Option.map (fun s -> s.ToLowerInvariant ())
    |> Option.defaultValue "noreply@example.com"
```

### Before and after: independent Options (`map2`, `map3`, `apply`)

Skip: nested matches to combine independent values.

```fsharp
let combine (a: int option, b: int option) =
    match a with
    | Some x ->
        match b with
        | Some y -> Some (x + y)
        | None -> None
    | None -> None
```

Use: `Option.map2` for two values, `Option.map3` for three, or a one-line `apply` helper for four
or more.

```fsharp
let combine (a: int option, b: int option) =
    Option.map2 (+) a b

// For 4+ independent options, lift a curried constructor with apply:
let optionApply fOpt xOpt = Option.map2 (fun f x -> f x) fOpt xOpt

let summary (nameOpt: string option, pctOpt: int option) =
    let makeSummary (name: string) (pct: int) = $"{name}:{pct}%%"
    optionApply (optionApply (Some makeSummary) nameOpt) pctOpt
```

### Lazy fallback: `orElseWith` vs `orElse`

Use `Option.orElseWith` (and `Option.defaultWith`) whenever the fallback allocates, queries a store,
or performs work. `Option.orElse` and `Option.defaultValue` evaluate their argument eagerly before
the call.

```fsharp
let resolveConfig (primary: string option, loadFallback: unit -> string option) =
    primary |> Option.orElseWith loadFallback
```

## Result combinator map (Ok and Error tracks)

`FSharp.Core.Result` provides the core primitives; `FsToolkit.ErrorHandling.Result` completes both
tracks with `apply`, `orElseWith`, `either`, `eitherMap`, `tee`, and `teeError`.

| Track | Goal | Combinator | Source |
| --- | --- | --- | --- |
| `Ok` | Transform success value | `Result.map f` | `FSharp.Core` |
| `Ok` | Chain fallible step | `Result.bind f` | `FSharp.Core` |
| `Ok` | Combine multiple results | `Result.map2`, `Result.map3`, `Result.apply` | `FsToolkit.ErrorHandling` |
| `Ok` | Run validation check, keep value | `Result.check f` | `FsToolkit.ErrorHandling` |
| `Ok` | Observe success without changing track | `Result.tee f` | `FsToolkit.ErrorHandling` |
| `Error` | Translate or wrap error value | `Result.mapError f` | `FSharp.Core` |
| `Error` | Recover or fallback on error | `Result.orElse`, `Result.orElseWith` | `FsToolkit.ErrorHandling` |
| `Error` | Replace error value | `Result.setError`, `Result.withError` | `FsToolkit.ErrorHandling` |
| `Error` | Observe error (log/metric) | `Result.teeError f` | `FsToolkit.ErrorHandling` |
| Both | Transform both tracks | `Result.eitherMap onOk onError` | `FsToolkit.ErrorHandling` |
| Both | Fold both tracks into one value | `Result.either onOk onError` | `FsToolkit.ErrorHandling` |
| Boundary | Unwrap `Ok` or compute default from error | `Result.defaultValue` / `Result.defaultWith` | `FSharp.Core` |

### Before and after: both Ok and Error paths

Skip: nested matches duplicating error translation on every branch.

```fsharp
let parsePort (raw: string) =
    match tryParseInt raw with
    | Ok n ->
        match checkRange (1, 65535) n with
        | Ok valid -> Ok (valid + 1000)
        | Error e -> Error (formatError e)
    | Error e -> Error (formatError e)
```

Use: chain `Ok` steps with `Result.bind` and `Result.map`, then transform the `Error` track once
with `Result.mapError`.

```fsharp
let parsePort (raw: string) =
    raw
    |> tryParseInt
    |> Result.bind (checkRange (1, 65535))
    |> Result.map (fun valid -> valid + 1000)
    |> Result.mapError formatError
```

### Before and after: Error-track recovery (`Result.orElseWith`)

Skip: matching on `Error` and re-running downstream checks inside the error branch.

```fsharp
let parsePortWithDefault (defaultPort: int) (raw: string) =
    match tryParseInt raw with
    | Ok n ->
        match checkRange (1, 65535) n with
        | Ok valid -> Ok valid
        | Error e -> Error (formatError e)
    | Error EmptyInput ->
        match checkRange (1, 65535) defaultPort with
        | Ok valid -> Ok valid
        | Error e -> Error (formatError e)
    | Error e -> Error (formatError e)
```

Use: recover on the `Error` track with `Result.orElseWith`, then continue the single flat pipeline.

```fsharp
open FsToolkit.ErrorHandling

let parsePortWithDefault (defaultPort: int) (raw: string) =
    raw
    |> tryParseInt
    |> Result.orElseWith (function
        | EmptyInput -> Ok defaultPort
        | other -> Error other)
    |> Result.bind (checkRange (1, 65535))
    |> Result.mapError formatError
```

## When a `match` on Option or Result IS warranted

Do not force a combinator when a single non-nested `match` is clearer:

1. **Terminal boundary mapping** where `Ok`/`Error` (or `Some`/`None`) branch into distinct
   transport responses, status codes, or UI views and `Result.either` would be harder to read.
2. **Error-case dispatch at the boundary** where different error DU cases require different HTTP
   codes or recovery actions:

```fsharp
// Warranted: one flat boundary match, zero nesting
let toHttpResponse (res: Result<Order, OrderError>) =
    match res with
    | Ok order -> Results.Ok order
    | Error (NotFound id) -> Results.NotFound $"Order {id} not found"
    | Error (ValidationFailed msg) -> Results.BadRequest msg
    | Error Conflict -> Results.Conflict ()
```

Never nest a second `match` on `Option` or `Result` inside an arm of the first `match`. Extract a
combinator step or move into a `FsToolkit.ErrorHandling` computation expression instead.
