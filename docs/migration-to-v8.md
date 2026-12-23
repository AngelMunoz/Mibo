---
title: Migrating to Mibo v8
category: Migrating
categoryindex: 12
index: 0
---

# Migrating to Mibo v8

Mibo v8 drops `net8.0`, removes deprecated APIs from v6, extends `IAudio` and `IInput`, changes two Raylib defaults, and replaces `string` errors with typed unions in `Occupancy` and `Mibo.Markup`. `Mibo.Adaptive` moves to `2.0.0` alongside it.

> **Agent note:** Migrate in this order: (1) update target frameworks and package versions, (2) fix compile errors from removed APIs and interface members, (3) update `Occupancy.scan` and `Mibo.Markup` `Error` handlers, (4) check Raylib `TargetFPS` and `IInputMapper.Update()` behavior.

## 1. Target framework, SDK, and dependencies

| Requirement | v7 | v8 |
| --- | --- | --- |
| Library target framework | `net8.0;net10.0` | `net10.0` only |
| `FSharp.Core` | 8.x+ | `10.0.100` or newer |
| Building Mibo from source | .NET 10 SDK | .NET SDK `11.0.101` or later 11.x (Central Package Management) |
| `Mibo.Adaptive` | `1.0.1` | `2.0.0` (`net10.0` only) |
| `AssimpNetter` (MonoGame) | `6.0.4` | `6.0.5` |
| `Mibo.Templates` | `7.1.0` (`7.*` refs) | `8.0.0` (`8.*` refs) |

Update consumer `.fsproj` files to `<TargetFramework>net10.0</TargetFramework>` and `Mibo.*` references to `8.*`. If your project references `AssimpNetter` directly, bump it to `6.0.5`.

## 2. Removed deprecated APIs

Every `[<Obsolete>]` API from v6 is removed in v8. See [Migrating to Mibo v6](migration-to-v6.html) for full replacement patterns.

| Removed | Replacement |
| --- | --- |
| `HexGrid`, `HexLayout`, `HexGridSection` | `CellGrid2D.createHex` and Flow DSL |
| `LayeredGrid2D`, `LayeredLayout`, `LayeredHexGrid`, `LayeredHexLayout` | Dictionary of `CellGrid2D` |
| `CellGrid3D`, `Layout3D`, `GridSection3D`, `HexGrid3D`, `HexLayout3D`, `HexGrid3DSection`, `Grid3DSpatial`, `Hex3DSpatial` | `CellGrid2D` with per-column height (`BoundingBox` remains) |
| `LayeredGrid3D`, `LayeredLayout3D`, `LayeredHexGrid3D`, `LayeredHexLayout3D` | Dictionary of `CellGrid2D` |
| `Platformer`, `TopDown`, `Terrain`, `Interior` stamp modules | Flow DSL |
| `Draw.renderCellGrid*`, `Draw.renderHexGrid*`, `CellGridRenderer3D`, `HexGrid3DRenderer`, `InstancedRenderContext.RenderCellGrid*`/`RenderHexGrid*` | `InstancedRenderContext.RenderInstanced` or `RenderWindowInstanced` with `CellGrid2D` |
| Backend `Draw`, `Draw3D`, `LightDraw`, `ParticleDraw` modules | `Mibo.Elmish.Graphics.Draw` (`LightCommands` and `ParticleCommands` remain) |
| `RenderBuffer3D.AddDrawMesh`, `AddDrawInstanced` | `AddDrawMeshSlice`, `AddDrawInstancedSlice` (pass `0, 0` for self-contained meshes) |
| `LightBuffers.defaults` | `LightBuffers.create` (for example, `LightBuffers.create 3 8 4`) |

> **Agent note:** Do not replace removed `CellGrid3D` / `HexGrid` calls with local compatibility wrappers. Move them to `CellGrid2D`, Flow, and `InstancedRenderContext.RenderInstanced` / `RenderWindowInstanced`.

## 3. Interface breaking changes

Games that use Mibo's built-in hosts need no edits. External implementations of `IAudio` or `IInput` (such as test fakes) must implement these new members:

### `IAudio` (`Mibo.Audio`)

- Named looping channels:
  - `PlayLoop: channel: string * key: string -> unit`
  - `StopLoop: channel: string -> unit`
  - `StopAllLoops: unit -> unit`
  - `PauseLoop: channel: string -> unit`
  - `ResumeLoop: channel: string -> unit`
  - `SetLoopVolume: channel: string * volume: float32 -> unit`
  - `FadeLoop: channel: string * targetVolume: float32 * seconds: float32 -> unit`
  - `LoopVolume: channel: string -> float32`
- Portable 3D spatial audio:
  - `SetListener3D: listener: AudioListener3D -> unit`
  - `SetSpatialConfig: config: SpatialConfig3D -> unit`
  - `SpatialConfig: unit -> SpatialConfig3D`
  - `Play3D: key: string * emitter: AudioEmitter3D -> unit`
  - `Play3D: key: string * emitter: AudioEmitter3D * voice: Voice -> unit`
  - `Play3D: key: string * emitter: AudioEmitter3D * mode: SpatialMode -> unit`
  - `Play3D: key: string * emitter: AudioEmitter3D * voice: Voice * mode: SpatialMode -> unit`

### `IInput` (`Mibo.Input`)

- `IsKeyDown: key: KeyCode -> bool`
- `IsMouseButtonDown: button: MouseButtonCode -> bool`
- `IsGamepadButtonDown: player: int * button: GamepadButtonCode -> bool`

> **Agent note:** `KeyCode.tryParse`, `MouseButtonCode.tryParse`, and `GamepadButtonCode.tryParse` are new helpers. In unit test fakes, back the `Is*Down` members with `HashSet` collections.

## 4. Behavioral breaking changes (Raylib)

- **Default frame cap:** omitting `GameConfig.TargetFPS` now caps Raylib at **60 FPS** instead of running uncapped, matching MonoGame. Set `GameConfig.withTargetFPS 0` to keep Raylib uncapped.
- **`IInputMapper.Update()` edges:** Raylib now derives `Started` and `Released` from held-state transitions through `IInput` instead of native edge polling. A press and release that both occur between two `Update()` calls can be missed. (`InputMapper.subscribe` still uses input deltas.)

## 5. Typed `Result` error unions

`Occupancy.scan` and `Mibo.Markup` no longer return `Result<_, string>`.

| Surface | Before | After | Formatter |
| --- | --- | --- | --- |
| `Occupancy.scan` | `Result<Occupancy, string>` | `Result<Occupancy, OccupancyError>` | `OccupancyError.format` |
| `Xml.parse`, `Kdl.parse`, `Doc`, `DocFlow` | `Result<_, string>` | `Result<_, MarkupError>` | `MarkupError.format` |

```fsharp
// Before
match Occupancy.scan spanOf grid with
| Ok occ -> occ
| Error reason -> failwith reason

// After (format for display, or match OccupancyError cases directly)
match Occupancy.scan spanOf grid with
| Ok occ -> occ
| Error err -> failwith (OccupancyError.format err)
```

```fsharp
// Before
match DocFlow.buildLayers (surface, src) with
| Ok layers -> layers
| Error reason -> failwith reason

// After (match err.Failure on MarkupFailure, read err.Location, or format)
match DocFlow.buildLayers (surface, src) with
| Ok layers -> layers
| Error err -> failwith (MarkupError.format err)
```

Layer occupancy failures from `DocFlow.buildLayers` arrive as `MarkupFailure.LayerOccupancy(layerName, occupancyError)`.

> **Agent note:** Use `Result.mapError OccupancyError.format` or `Result.mapError MarkupError.format` only at display/logging boundaries. Inside logic and tests, match `OccupancyError` and `err.Failure` (`MarkupFailure`) directly.

## 6. Templates and MonoGame content

- MonoGame starter templates (`mibo-mg-2d`, `mibo-mg-2d-adaptive`, `mibo-mg-3d`, `mibo-mg-3d-adaptive`) replace `.mgcb` files and `dotnet-mgcb` tools with an F# Content Builder project (`Content/<Name>.Content.fsproj`).
- Existing games with `.mgcb` files keep working; new projects add assets in `Content/Builder/Builder.fs` via `content.Include(...)`.
- All 8 templates wire `Program.withAgent` / `AdaptiveProgram.withAgent` under `#if DEBUG` (inactive unless started with `--agent` or `MIBO_AGENT=1`).

## Quick check after upgrading

1. Run `dotnet build` and resolve any removed-API or interface errors.
2. Replace `string` assumptions on `Occupancy.scan` and `Mibo.Markup` `Error` branches.
3. On Raylib, pass `GameConfig.withTargetFPS 0` if your game relies on uncapped frame rate.
4. Check `RenderBuffer2D` disposal if you construct `RenderBuffer2D` directly on Raylib (`Renderer2D.Dispose` now disposes its internal buffer).
