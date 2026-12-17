# Heavy Option and Result Composition with FsToolkit.ErrorHandling

Switch from standalone `FSharp.Core` combinators to `FsToolkit.ErrorHandling` when any of these
hold:

1. Three or more dependent `Option` or `Result` steps need earlier bound values in scope.
2. A workflow mixes `Option` and `Result` (`Result<'a option, 'err>`, optional fields inside a
   `Result` flow, or turning `None` into a typed `Error`).
3. A workflow combines `Task` or `Async` with `Result` or `Option`.
4. You need applicative error accumulation across multiple independent validations instead of
   fail-fast short-circuiting.
5. You need to traverse a collection of fallible operations (`List.traverseResultM` /
   `List.traverseResultA`).

Note for `FsToolkit.ErrorHandling` 5.x: `TaskResult`, `TaskOption`, and `TaskResultOption` are
built into the core `FsToolkit.ErrorHandling` NuGet package. Applicative `let! ... and! ...` lives
in `validation {}`, while `result {}` and `option {}` are fail-fast monadic builders.

## Computation expression guide

| Expression | Value shape | Semantics |
| --- | --- | --- |
| `option {}` / `voption {}` | `'a option` / `'a voption` | Fail-fast on `None` / `ValueNone` |
| `result {}` | `Result<'a, 'err>` | Fail-fast on `Error` |
| `resultOption {}` | `Result<'a option, 'err>` | Short-circuit on `Error` or `Ok None` |
| `validation {}` | `Validation<'a, 'err>` (`Result<'a, 'err list>`) | Accumulates all errors via `let! ... and! ...` |
| `taskResult {}` | `Task<Result<'a, 'err>>` | Async `Task` + fail-fast `Result` |
| `taskOption {}` | `Task<'a option>` | Async `Task` + fail-fast `Option` |
| `taskResultOption {}` | `Task<Result<'a option, 'err>>` | Async `Task` + `Result` + `Option` |
| `asyncResult {}` | `Async<Result<'a, 'err>>` | F# `Async` + fail-fast `Result` |

## Key bridge and traversal combinators

| Combinator | Converts / does |
| --- | --- |
| `Result.requireSome err opt` | `'a option -> Result<'a, 'err>` (`None` becomes `Error err`) |
| `Result.requireSomeWith thunk opt` | Lazy error construction when `opt` is `None` |
| `Result.requireNone err opt` | Fails with `err` if `Some` |
| `Result.requireTrue err flag` | `bool -> Result<unit, 'err>` |
| `Result.requireNotNull err value` | Non-null guard into `Result` |
| `Option.traverseResult f opt` | Runs `f : 'a -> Result<'b, 'err>` inside `Option`, yielding `Result<'b option, 'err>` |
| `List.traverseResultM f xs` | Fail-fast traversal: `'a list -> Result<'b list, 'err>` |
| `List.traverseResultA f xs` | Error-accumulating traversal: `'a list -> Result<'b list, 'err list>` |
| `Result.apply` / `<!>` / `<*>` | Applicative lifting on `Result` (operators in `FsToolkit.ErrorHandling.Operator.Result`) |
| `Result.either onOk onErr` | Terminal fold over both `Ok` and `Error` |
| `Result.eitherMap onOk onErr` | Map both `Ok` and `Error` in one step |
| `Result.orElse` / `Result.orElseWith` | Recover on the `Error` track |
| `Result.tee` / `Result.teeError` | Run side effects (logging, metrics) without altering the track |

## Worked examples

### 1. Mixing Option and Result (`result {}` + `Result.requireSome` + `Option.traverseResult`)

Skip: three nested matches bridging `Option` lookups into `Result`.

```fsharp
let customerDiscount (customerId: int) =
    match tryFindCustomer customerId with
    | None -> Error (CustomerNotFound customerId)
    | Some customer ->
        match customer.DiscountCode with
        | None -> Ok 0
        | Some code ->
            match tryFindCoupon code with
            | None -> Error (CouponNotFound code)
            | Some coupon -> Ok coupon.Percent
```

Use: flat `result {}` with `Result.requireSome` for required options and `Option.traverseResult` for
optional fields whose lookup can fail.

```fsharp
open FsToolkit.ErrorHandling

let customerDiscount (customerId: int) =
    result {
        let! customer =
            tryFindCustomer customerId
            |> Result.requireSome (CustomerNotFound customerId)

        let! couponOpt =
            customer.DiscountCode
            |> Option.traverseResult (fun code ->
                tryFindCoupon code
                |> Result.requireSome (CouponNotFound code))

        return
            couponOpt
            |> Option.map (fun c -> c.Percent)
            |> Option.defaultValue 0
    }
```

### 2. Optional lookup inside a fallible store (`resultOption {}`)

When repositories return `Result<'a option, 'err>` (error = I/O failure, `Ok None` = not found),
`resultOption {}` removes double matching on both `Result` and `Option`.

```fsharp
open FsToolkit.ErrorHandling

let lookupDiscount (customerId: int) : Result<int option, CheckoutError> =
    resultOption {
        let! customer = lookupCustomerResult customerId
        let! code = customer.DiscountCode
        let! coupon = lookupCouponResult code
        return coupon.Percent
    }
```

### 3. Error accumulation with `validation {}` and `and!`

Use `validation {}` whenever callers need every validation error at once (API request validation,
form parsing, config loading).

```fsharp
open FsToolkit.ErrorHandling

let validateCheckout (input: CheckoutInput) : Validation<CheckoutOrder, CheckoutError> =
    validation {
        let! email = validateEmail input.Email
        and! qty = validateQty input.QtyText
        and! discount =
            input.CouponCode
            |> Option.traverseResult (fun code ->
                tryFindCoupon code
                |> Result.requireSome (CouponNotFound code)
                |> Result.map (fun c -> c.Percent))
            |> Result.map (Option.defaultValue 0)

        return { Email = email; Qty = qty; DiscountPercent = discount }
    }
```

### 4. Fail-fast vs error-accumulating collection traversal

```fsharp
open FsToolkit.ErrorHandling

// Stops at the first invalid item -> Result<int list, CheckoutError>
let parseAllFailFast (inputs: string list) =
    inputs |> List.traverseResultM validateQty

// Collects every invalid item -> Result<int list, CheckoutError list>
let parseAllAccumulate (inputs: string list) =
    inputs |> List.traverseResultA validateQty
```

### 5. Async I/O + Option + Result (`taskResult {}`)

```fsharp
open System.Threading.Tasks
open FsToolkit.ErrorHandling

let loadDiscountAsync (customerId: int) : Task<Result<int, CheckoutError>> =
    taskResult {
        let! customer =
            loadCustomerAsync customerId
            |> TaskResult.requireSome (CustomerNotFound customerId)

        let discount =
            customer.DiscountCode
            |> Option.bind tryFindCoupon
            |> Option.map (fun c -> c.Percent)
            |> Option.defaultValue 0

        return discount
    }
```
