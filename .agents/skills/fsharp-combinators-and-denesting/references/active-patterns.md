# De-nesting Deep Discriminated Unions and Branches with Active Patterns

Deep Discriminated Unions (unions wrapping unions) and multi-level `if`/`elif`/`match` pyramids
hide business intent behind structural plumbing. Use Active Patterns and Partial Active Patterns to
name the domain partitions once and flatten every call site to a single `match`.

## Which active pattern to pick

| Form | Syntax | Return type | When to use |
| --- | --- | --- | --- |
| Single-case (total) | `let (\|View\|) x = ...` | `'T` | Project or normalize a deep DU wrapper into one uniform view |
| Multi-case (total) | `let (\|A\|B\|C\|) x = ...` | `Choice<...>` (up to 7 cases) | Exhaustive domain partition; compiler enforces all cases at every call site |
| Partial | `let (\|Match\|_\|) x = ...` | `'T option` or `bool` | Open predicate, parser, or subset matcher; combine with `&` or parameters |
| Struct partial | `[<return: Struct>] let (\|Match\|_\|) x = ...` | `'T voption` | Partial pattern on a hot path; avoids heap allocation on match |

For nullable .NET interop on F# 9+, use the built-in `| Null | NonNull x |` active pattern instead
of nested `if isNull x` checks.

## Worked examples

### 1. Flattening deep Discriminated Unions (single-case + multi-case total)

Domain model with three levels of nested unions (`OrderEvent` -> `PaymentMethod` ->
`GatewayOutcome` -> `DeclineReason`):

```fsharp
type DeclineReason =
    | InsufficientFunds
    | ExpiredCard
    | RateLimited of retryAfterSec: int
    | NetworkTimeout of attempt: int

type GatewayOutcome =
    | Approved of authCode: string
    | Declined of DeclineReason

type PaymentMethod =
    | Card of last4: string * GatewayOutcome
    | BankTransfer of reference: string * GatewayOutcome

type OrderEvent =
    | PaymentProcessed of orderId: int * PaymentMethod
    | OrderCancelled of orderId: int * reason: string
```

Skip: four levels of nested `match` plus an inner `if`/`else`.

```fsharp
let handleEvent (evt: OrderEvent) =
    match evt with
    | OrderCancelled (orderId, reason) -> CloseOrder (orderId, reason)
    | PaymentProcessed (orderId, method) ->
        match method with
        | Card (_, outcome)
        | BankTransfer (_, outcome) ->
            match outcome with
            | Approved authCode -> Fulfill (orderId, authCode)
            | Declined decline ->
                match decline with
                | RateLimited sec -> RetryPayment (orderId, sec)
                | NetworkTimeout attempt ->
                    if attempt < 3 then RetryPayment (orderId, attempt * 5)
                    else AskNewPaymentMethod (orderId, "gateway unavailable")
                | InsufficientFunds -> AskNewPaymentMethod (orderId, "insufficient funds")
                | ExpiredCard -> AskNewPaymentMethod (orderId, "expired card")
```

Use: a single-case active pattern unwraps `PaymentMethod`, and a multi-case total active pattern
partitions `DeclineReason` exhaustively. The handler stays flat and compiler-checked.

```fsharp
let (|Outcome|) (method: PaymentMethod) =
    match method with
    | Card (_, outcome)
    | BankTransfer (_, outcome) -> outcome

let (|RetryAfter|TerminalDecline|) (decline: DeclineReason) =
    match decline with
    | RateLimited sec -> RetryAfter sec
    | NetworkTimeout attempt when attempt < 3 -> RetryAfter (attempt * 5)
    | NetworkTimeout _ -> TerminalDecline "gateway unavailable"
    | InsufficientFunds -> TerminalDecline "insufficient funds"
    | ExpiredCard -> TerminalDecline "expired card"

let handleEvent (evt: OrderEvent) =
    match evt with
    | OrderCancelled (orderId, reason) -> CloseOrder (orderId, reason)
    | PaymentProcessed (orderId, Outcome (Approved authCode)) -> Fulfill (orderId, authCode)
    | PaymentProcessed (orderId, Outcome (Declined (RetryAfter sec))) -> RetryPayment (orderId, sec)
    | PaymentProcessed (orderId, Outcome (Declined (TerminalDecline msg))) -> AskNewPaymentMethod (orderId, msg)
```

### 2. Flattening nested `if` / `match` parsing trees with struct partial patterns

Skip: nested `if` / `match` / `if` checks for string prefix, integer parsing, and range guard.

```fsharp
let route (path: string) =
    if path.StartsWith ("/orders/", StringComparison.OrdinalIgnoreCase) then
        let rest = path.Substring 8
        match Int32.TryParse rest with
        | true, id ->
            if id > 0 then $"order:{id}"
            else "invalid"
        | false, _ -> "invalid"
    elif path.StartsWith ("/health", StringComparison.OrdinalIgnoreCase) then
        "ok"
    else
        "not-found"
```

Use: small reusable `[<return: Struct>]` partial active patterns composed inline in one flat
`match`.

```fsharp
[<return: Struct>]
let (|HasPrefix|_|) (prefix: string) (value: string) =
    if value.StartsWith (prefix, StringComparison.OrdinalIgnoreCase) then
        ValueSome (value.Substring prefix.Length)
    else
        ValueNone

[<return: Struct>]
let (|IntValue|_|) (value: string) =
    match Int32.TryParse value with
    | true, n -> ValueSome n
    | false, _ -> ValueNone

[<return: Struct>]
let (|Positive|_|) (n: int) =
    if n > 0 then ValueSome n else ValueNone

let route (path: string) =
    match path with
    | HasPrefix "/orders/" (IntValue (Positive id)) -> $"order:{id}"
    | HasPrefix "/orders/" _ -> "invalid"
    | HasPrefix "/health" _ -> "ok"
    | _ -> "not-found"
```

### 3. Combining partial active patterns with `&` (AND patterns)

Partial patterns do not have to be mutually exclusive. Join independent recognizers with `&`
instead of nesting `if` statements inside `match` arms.

```fsharp
[<return: Struct>]
let (|NonEmpty|_|) (s: string) =
    if String.IsNullOrWhiteSpace s then ValueNone else ValueSome (s.Trim ())

[<return: Struct>]
let (|MaxLen|_|) (limit: int) (s: string) =
    if s.Length <= limit then ValueSome () else ValueNone

let classifyTag (raw: string) =
    match raw with
    | NonEmpty trimmed & MaxLen 12 -> $"valid:{trimmed}"
    | NonEmpty _ -> "too-long"
    | _ -> "empty"
```

## Plain nested pattern syntax vs Active Patterns

Use plain nested pattern syntax (`| Outer (Inner x) -> ...`) when destructuring a simple two-level
DU once with no predicates or transformation. Introduce an active pattern when:

- Matching reaches three or more levels deep across nested DUs.
- Structural destructuring mixes with guards, parsing, or business predicates.
- More than one call site needs the same domain view or partition.
- You want to hide internal DU representation behind a stable pattern surface (per the F# Component
  Design Guidelines).
