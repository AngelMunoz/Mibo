# Changelog

## [Unreleased]

## [2.0.0] - 2026-12-23

### Changed

- **Mibo.Adaptive — Breaking:** the package now targets `net10.0` only; the `net8.0` target is removed. Consumers must move to `net10.0` and use `FSharp.Core` 10.0.100 or newer.
- **Build — Breaking:** building from source requires .NET SDK `11.0.101` or a later 11.x release. Package versions are managed with Central Package Management.

### Fixed

- **Mibo.Adaptive:** `CVal.UpdateTo`, `CSet.updateTo`, `CMap.updateTo`, and `CList.updateTo` compare against pending writes inside a transaction, so reverting changes in the same transaction commits the final value.
- **Mibo.Adaptive:** `CMap.remove` after `CMap.addOrUpdate` (and `CMap.postRemove` after `CMap.postAddOrUpdate`) on an existing key in the same batch removes the key instead of keeping the pre-batch entry.
- **Mibo.Adaptive:** `AList.GetSlice` handles open-ended slices (`xs.[0..]`, `xs.[..]`) without 32-bit integer overflow.
- **Mibo.Adaptive:** exceptions thrown while committing a transaction preserve their original stack trace.
- **Mibo.Adaptive:** adaptive collections recover cleanly if initialization fails, without leaving stale subscriptions or partial contents behind.

## [1.0.1] - 2026-08-21

### Fixed

- Chained derived maps no longer freeze after certain read and write orders: an upstream removal or update now propagates to chained `AMap.joinOn` stages, `tryFind`/`fold` tails, and other derived maps on the next read.

## [1.0.0] - 2026-08-11

### Added

- Mibo.Adaptive — the adaptive-data library, adopted from AdaptiveSlop in its entirety (dependency-free; the Mibo integration lives in Mibo.Core).
- Pull-evaluate incremental computation: push-mark, pull-evaluate core with per-thread ambient graphs and cross-thread posting for the changeable collections.
- `CVal`/`AVal` value model with lazy scalar escapes — version-bump writes and read-time gates (per-key/per-position precise escapes for the collections).
- Adaptive collections with FDA parity: `ASet`/`CSet`, `AMap`/`CMap`, `AList`/`CList`, including `AMap.joinOn`, `groupBy`, `difference`, the `*A` reduction family, and the `mapA` family with extension points.
- Zero-allocation two-source drains and the collection algebra (dirty cache, journal-and-drain nodes with a correct dirty-indicator version).
- Changeable nodes round-trip through `System.Text.Json` with zero options (self-registering converters).
- `Transaction` and `Posting` primitives for batched writes and cross-thread effects.
- Mibo.Core — `AdaptiveProgram`/`AdaptiveHeadless`: the adaptive counterpart of the MVU `Program` shell (graph-building context, frame builders, restart/exit requests, fixed-step and headless runners).
- Mibo.Raylib/Mibo.MonoGame — `AdaptiveRaylibGame` and `AdaptiveMonoGameGame` hosts that drive an `AdaptiveHeadless` runner from the backend's frame loop.
- Tests and benchmarks: `Mibo.Adaptive.Tests` (xunit + FsCheck property suite) and `Mibo.Adaptive.Benchmarks` (BenchmarkDotNet, compared against FSharp.Data.Adaptive).
