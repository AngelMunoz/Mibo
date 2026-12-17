---
name: fsharp-combinators-and-denesting
description: Replace nested match and if/elif pyramids in F# with flat combinators for Option, ValueOption, and Result (on both Ok and Error tracks), FsToolkit.ErrorHandling computation expressions and helpers for heavy or mixed Option/Result/Task flows, and Active Patterns or Partial Active Patterns for deep Discriminated Unions and multi-branch conditions. Use whenever you write or refactor F# Option or Result handling, see nested match expressions or if/else chains, mix Option and Result, match deep Discriminated Unions, or the user says combinators, de-nest, flatten match, Option.bind, Result.mapError, FsToolkit.ErrorHandling, or active patterns.
compatibility: The proof project requires the .NET 10 SDK, NuGet access for FsToolkit.ErrorHandling 5.2.0, and PowerShell 7.2 or later. Verified on win-x64.
---

# F# combinators and de-nesting

Nested `match` and `if`/`elif` pyramids hide domain intent inside structural plumbing. Keep F#
control flow flat with four tools: combinators for `Option`/`ValueOption`, symmetric combinators
for both `Ok` and `Error` tracks of `Result`, `FsToolkit.ErrorHandling` for heavy or mixed flows,
and Active Patterns for deep Discriminated Unions and complex branches.

## Rules

1. **No nested `match` on `Option` or `ValueOption`.** Compose `map`, `bind`, `filter`, `flatten`,
   `map2`/`map3`, `apply`, `orElse`/`orElseWith`, `defaultValue`/`defaultWith`, and `ofObj` instead
   of matching `Some`/`None` at every step. Use `ValueOption` on allocation-sensitive paths.

   ```fsharp
   // Skip: nested match pyramid
   let activeEmail (userOpt: User option) =
       match userOpt with
       | Some u ->
           if u.IsActive then
               match u.Email with
               | Some e -> e.Trim().ToLowerInvariant ()
               | None -> "noreply@example.com"
           else "noreply@example.com"
       | None -> "noreply@example.com"

   // Use: flat combinator pipeline
   let activeEmail (userOpt: User option) =
       userOpt
       |> Option.filter (fun u -> u.IsActive)
       |> Option.bind (fun u -> u.Email)
       |> Option.map (fun e -> e.Trim().ToLowerInvariant ())
       |> Option.defaultValue "noreply@example.com"
   ```

   Use `Option.orElseWith` and `Option.defaultWith` when the fallback allocates or computes.
   Combine 2–3 independent options with `Option.map2`/`Option.map3`, or lift 4+ arguments with a
   one-line `optionApply fOpt xOpt = Option.map2 (fun f x -> f x) fOpt xOpt`.

2. **Treat `Result` `Ok` and `Error` tracks symmetrically.** Do not stop at `Result.map` and
   `Result.bind` for `Ok` only to fall back to nested `match` on `Error`. Transform errors with
   `Result.mapError`, recover on the error track with `Result.orElse`/`Result.orElseWith`, observe
   errors with `Result.teeError`, and fold both tracks at boundaries with `Result.either` or
   `Result.defaultWith`.

   ```fsharp
   // Skip: matching Error only to run the same downstream validation twice
   match tryParseInt raw with
   | Ok n -> checkRange (1, 65535) n |> Result.mapError formatError
   | Error EmptyInput -> checkRange (1, 65535) defaultPort |> Result.mapError formatError
   | Error e -> Error (formatError e)

   // Use: recover on Error, then keep one flat pipeline
   raw
   |> tryParseInt
   |> Result.orElseWith (function EmptyInput -> Ok defaultPort | e -> Error e)
   |> Result.bind (checkRange (1, 65535))
   |> Result.mapError formatError
   ```

   Only write an explicit `match` on `Option` or `Result` at a terminal boundary where branches
   produce unrelated transport responses or distinct side effects, and keep it one level deep.
   See [references/option-and-result-combinators.md](references/option-and-result-combinators.md).

3. **Use `FsToolkit.ErrorHandling` for heavy or mixed `Option` and `Result` flows.** Switch from
   bare `FSharp.Core` pipes when a workflow mixes `Option` and `Result`, spans 3+ dependent steps
   that keep earlier values in scope, adds `Task`/`Async`, or needs applicative error accumulation.

   - `result {}` + `Result.requireSome` + `Option.traverseResult`: mix required and optional values
     inside a fallible flow without nested matches.
   - `option {}` / `voption {}` / `resultOption {}`: chain dependent `Option` or
     `Result<'a option, 'err>` lookups.
   - `validation {}` with `let! ... and! ...`: accumulate every independent validation error
     (`Validation<'a, 'err>`), instead of fail-fast short-circuiting.
   - `taskResult {}` / `taskOption {}` / `asyncResult {}`: keep async I/O + `Option`/`Result` flat.
   - `List.traverseResultM` (fail-fast) and `List.traverseResultA` (accumulate): lift collection
     validation without manual loops.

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

           return couponOpt |> Option.map (fun c -> c.Percent) |> Option.defaultValue 0
       }
   ```

   See [references/fstoolkit-errorhandling.md](references/fstoolkit-errorhandling.md).

4. **Flatten deep Discriminated Unions and `if`/`match` pyramids with Active Patterns.** When
   matching crosses nested DUs (unions inside unions) or mixes structural destructuring with guards
   and parsing, extract Active Patterns and match once at the top level.

   - **Single-case `(|View|)`**: unwrap or normalize a nested DU layer into one uniform projection.
   - **Multi-case `(|A|B|C|)`** (up to 7 cases): partition a complex DU or condition into exhaustive
     domain states so the compiler still checks every case.
   - **Partial `(|Match|_|)`**: match subsets, parse strings, or check predicates. Compose with `&`
     (AND patterns) and pass parameters when reusable. Add `[<return: Struct>]` returning `voption`
     on hot paths to avoid heap allocations.

   ```fsharp
   let (|Outcome|) = function Card (_, o) | BankTransfer (_, o) -> o

   let (|RetryAfter|TerminalDecline|) = function
       | RateLimited sec -> RetryAfter sec
       | NetworkTimeout attempt when attempt < 3 -> RetryAfter (attempt * 5)
       | NetworkTimeout _ -> TerminalDecline "gateway unavailable"
       | InsufficientFunds -> TerminalDecline "insufficient funds"
       | ExpiredCard -> TerminalDecline "expired card"

   let handleEvent (evt: OrderEvent) =
       match evt with
       | OrderCancelled (id, reason) -> CloseOrder (id, reason)
       | PaymentProcessed (id, Outcome (Approved code)) -> Fulfill (id, code)
       | PaymentProcessed (id, Outcome (Declined (RetryAfter sec))) -> RetryPayment (id, sec)
       | PaymentProcessed (id, Outcome (Declined (TerminalDecline msg))) -> AskNewPaymentMethod (id, msg)
   ```

   Note on currying: pipeline combinators and parameterized active patterns are curried by design
   for `|>` and pattern application, matching Rule 2 of
   [fsharp-function-parameters](../fsharp-function-parameters/SKILL.md).
   See [references/active-patterns.md](references/active-patterns.md).

## Decision list

Apply in order when writing or refactoring branching F# code:

1. Single `Option` or `ValueOption` pipeline (1–3 linear steps): use `FSharp.Core` `Option` /
   `ValueOption` combinators (`map`, `bind`, `filter`, `flatten`, `map2`, `orElseWith`,
   `defaultValue`).
2. Single `Result` pipeline: use `Result.map`/`Result.bind` on `Ok` and
   `Result.mapError`/`Result.orElseWith`/`Result.teeError`/`Result.either` on `Error`.
3. Heavy `Option`/`Result` usage, mixed `Option` + `Result`, `Task`/`Async` + `Result`, or error
   accumulation: use `FsToolkit.ErrorHandling` (`result {}`, `resultOption {}`, `validation {}`,
   `taskResult {}`, `Result.requireSome`, `Option.traverseResult`, `List.traverseResultM`/`A`).
4. Deep nested Discriminated Unions (3+ levels or mixed with predicates) or multi-level
   `if`/`elif`/`match` chains: introduce single-case, multi-case, or `[<return: Struct>]` partial
   Active Patterns so the call site stays a single flat `match`.
5. Terminal boundary conversion (HTTP response, CLI exit, UI view): one flat `match` (or
   `Result.either`) is warranted; never nest a second `match` inside its arms.

## Checklist for review

List each of these in the diff:

- A `match` on `Option` or `ValueOption` that reimplements `map`, `bind`, `filter`, `flatten`,
  `orElseWith`, or `defaultValue`.
- Nested `match` expressions on `Option` or `Result` (either inside `Some`/`Ok` or inside
  `None`/`Error`).
- Duplicated error mapping or recovery inside `| Error e -> ...` instead of `Result.mapError` or
  `Result.orElseWith`.
- Eager `Option.orElse` / `Option.defaultValue` / `Result.defaultValue` wrapping a function call or
  allocation that should use `*With`.
- Manual `Option` + `Result` or `Task<Result<_, _>>` plumbing that `FsToolkit.ErrorHandling`
  replaces with `result {}`, `resultOption {}`, `validation {}`, or `taskResult {}`.
- Deeply nested DU `match` expressions or `if`/`elif`/`match` pyramids that an Active Pattern or
  Partial Active Pattern flattens.

Each item: fix it, or state the reason it stays.

## References

- [Option and Result combinator tables and examples](references/option-and-result-combinators.md)
- [FsToolkit.ErrorHandling workflows and combinators](references/fstoolkit-errorhandling.md)
- [Active Patterns and Partial Active Patterns for de-nesting](references/active-patterns.md)
- [Authoritative documentation and literature](references/sources.md)

## Verify

Run the bundled proof from the skill root:

```powershell
pwsh ./scripts/run.ps1
```

The runner builds and executes [scripts/Proof](scripts/Proof), asserting output parity between
nested baseline code and its flat `Option`, `ValueOption`, `Result`, `FsToolkit.ErrorHandling`,
and Active Pattern equivalents.
