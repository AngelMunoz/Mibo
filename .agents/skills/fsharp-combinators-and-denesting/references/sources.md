# Authoritative References

Primary documentation and foundational guides backing the rules in this skill.

## FSharp.Core API and language guides

- [Option module — FSharp.Core API Reference](https://fsharp.github.io/fsharp-core-docs/reference/fsharp-core-optionmodule.html) — Complete API for `map`, `map2`, `map3`, `bind`, `filter`, `flatten`, `orElse`, `orElseWith`, `defaultValue`, `defaultWith`, `ofObj`, `ofNullable`, `fold`, `iter`, `exists`, `forall`.
- [ValueOption module — FSharp.Core API Reference](https://fsharp.github.io/fsharp-core-docs/reference/fsharp-core-valueoption.html) — Struct-based `voption` equivalents of `Option` combinators for allocation-sensitive paths.
- [Result module — FSharp.Core API Reference](https://fsharp.github.io/fsharp-core-docs/reference/fsharp-core-resultmodule.html) — Built-in `map`, `mapError`, `bind`, `defaultValue`, `defaultWith`, `fold`, `toOption`, `toValueOption`.
- [Options — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/options) — Idiomatic option usage and zero-or-one-element combinator model.
- [Value Options — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/value-options) — When to choose `voption` over `option`.
- [Results — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/results) — Composable error-tolerant code and Railway-oriented programming with `Result`.

## FsToolkit.ErrorHandling

- [FsToolkit.ErrorHandling — Official Documentation (GitBook)](https://demystifyfp.gitbook.io/fstoolkit-errorhandling) — Computation expressions (`option`, `result`, `resultOption`, `validation`, `asyncResult`, `taskResult`, `taskOption`, `taskResultOption`), combinators (`apply`, `orElseWith`, `either`, `eitherMap`, `requireSome`, `teeError`), and collection traversals (`traverseResultM`, `traverseResultA`).
- [demystifyfp/FsToolkit.ErrorHandling — GitHub Repository](https://github.com/demystifyfp/FsToolkit.ErrorHandling) — Source code, release notes, and v5+ migration notes (`TaskResult` merged into core package; `and!` error accumulation in `validation {}`).

## Active Patterns, Pattern Matching, and Discriminated Unions

- [Active Patterns — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/active-patterns) — Single-case, multi-case (up to 7 cases), partial, parameterized, `[<return: Struct>]` partial patterns, and F# 9+ `Null`/`NonNull` active patterns.
- [Pattern Matching — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/pattern-matching) — Full pattern syntax including AND (`&`), OR (`|`), and nested DU destructuring.
- [Discriminated Unions — F# Language Reference (Microsoft Learn)](https://learn.microsoft.com/en-us/dotnet/fsharp/language-reference/discriminated-unions) — Designing and matching discriminated unions.

## Conceptual foundations

- [Map and Bind and Apply, Oh my! — Scott Wlaschin (F# for Fun and Profit)](https://fsharpforfunandprofit.com/series/map-and-bind-and-apply-oh-my.html) — Series index covering `map`, `apply`, `bind`, `traverse`, and `sequence` for elevated types.
  - [Understanding map and apply](https://fsharpforfunandprofit.com/posts/elevated-world/) — Lifting functions and combining independent elevated values with `apply`.
  - [Understanding bind](https://fsharpforfunandprofit.com/posts/elevated-world-2/) — Chaining dependent elevated computations without nested matches.
- [Railway Oriented Programming — Scott Wlaschin (F# for Fun and Profit)](https://fsharpforfunandprofit.com/rop/) — Two-track (`Ok` and `Error`) error-handling model behind `Result` combinators.
