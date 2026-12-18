# Mibo

Mibo is an Elmish-based F# game framework with two interchangeable backends — raylib-cs (`Mibo.Raylib`) and MonoGame (`Mibo.MonoGame`, DesktopGL/OpenGL and WindowsDX/DirectX) — designed to allow F# developers to write games using familiar patterns for all kinds of game genres and sizes.

Mibo aims to solve 80/20 of use cases for enabling developers to focus on game logic rather than boilerplate code, providing guidelines and architecture for structuring game game code, handling input, rendering, asset management, and time management among others.

General setup and usage instructions can be found in the [README.md](README.md) file.

## Imperatives

1. **NEVER PUSH WITHOUT PERMISSION.** Always ask before pushing to the remote.
2. **NEVER FORCE PUSH.** Tell the user they have to force push instead of you.
3. **Always run `dotnet fantomas .` before committing code.** Format all F# files before staging.
4. **Never use `Option.get` or `ValueOption.get`.** Always pattern match (`match`, `function`, `if ... then`) or use safe alternatives (`Option.defaultValue`, `Option.map`, `Array.choose`, etc.) to handle option values. Unchecked `.get` calls crash at runtime on `None`.
5. Pull requests made with the `gh` command should use a markdown file as the PR body, not inline escaped markdown strings.
6. Only report to me in ASD-STE100 Simplified Technical English

## Project Structure

All of the projects live in the `src` folder. The framework splits into two runtime lanes (MVU and Adaptive) on top of a shared kernel — neither lane depends on the other:

- `Mibo.Core`: Runtime-neutral kernel (GameContext/GameTime/RenderBuffer/IRenderer/Input contracts/SubId/Layout/Diagnostics). No backend, MVU, or adaptive dependency.
- `Mibo.Markup`: authored text documents for Flow levels — XML and KDL front-ends over one `Node` tree, the `Doc` resolver, and the `DocFlow` emitter (depends on `Mibo.Core`; build-time only)
- `Mibo.Mvu`: the Elmish/MVU runtime (Cmd/Sub/Program/Loop/Headless + MVU input subscription helpers; depends on `Mibo.Core`)
- `Mibo.Adaptive`: the dependency-free adaptive-data library (adopted from AdaptiveSlop)
- `Mibo.Adaptive.Mibo`: the Mibo-side adaptive runtime (AdaptiveProgram/AdaptiveHeadless; depends on `Mibo.Core` + `Mibo.Adaptive`)
- `Mibo.Raylib`: neutral raylib shell (renderers/camera/windowing/input polling; depends on `Mibo.Core`)
- `Mibo.Raylib.Mvu`: MVU host for raylib — `RaylibProgram`, `RaylibGame`, `InputMapper.subscribe` (depends on `Mibo.Raylib` + `Mibo.Mvu`)
- `Mibo.Raylib.Adaptive`: adaptive host for raylib — `AdaptiveRaylibGame`, `InputMapper.subscribeAdaptive` (depends on `Mibo.Raylib` + `Mibo.Adaptive.Mibo`)
- `Mibo.MonoGame`: neutral MonoGame shell, DesktopGL/OpenGL and WindowsDX/DirectX (depends on `Mibo.Core`)
- `Mibo.MonoGame.Mvu`: MVU host for MonoGame — `MonoGameProgram`, `MiboGame`, `InputMapper.subscribe` (depends on `Mibo.MonoGame` + `Mibo.Mvu`)
- `Mibo.MonoGame.Adaptive`: adaptive host for MonoGame — `AdaptiveMonoGameProgram`, `AdaptiveMonoGameGame`, `InputMapper.subscribeAdaptive` (depends on `Mibo.MonoGame` + `Mibo.Adaptive.Mibo`)
- `Mibo.Core.Tests` / `Mibo.Markup.Tests` / `Mibo.Mvu.Tests` / `Mibo.Adaptive.Mibo.Tests` / `Mibo.Raylib.Tests` / `Mibo.MonoGame.Tests` / `Mibo.Adaptive.Tests`: the per-package test suites
- `Templates`: the `Mibo.Templates` NuGet package — `dotnet new` starters for both runtimes: `mibo-2d`/`mibo-3d` (raylib) and `mibo-mg-2d`/`mibo-mg-3d` (MonoGame) scaffold the MVU runtime; the same names with an `-adaptive` suffix (`mibo-2d-adaptive`, `mibo-mg-3d-adaptive`, …) scaffold the adaptive runtime

Sample games live in a separate repository: [Mibo.Samples](https://github.com/AngelMunoz/Mibo.Samples) — including the 2D platformer, the 3D platformer, SpaceBattle, PingPong, and the FPS sample.

The documentation site is built using [FsDocs](https://fsprojects.github.io/FSharp.Formatting/) and lives in the `docs` folder.

## Project Considerations

The core abstractions of the library MUST NOT incur performance penalties for users. Abstractions should aim to be zero-cost or close to zero-cost.

- Prefer structs over classes unless struct size is too large.
- Prefer object expressions to classes.
- Avoid heap allocations in hot paths.
- If implementing an interface, use a struct instead of a class or object expression if that object is going to be in a hot path
- Favor arrays and spans over lists.
- Favor ArrayPool over allocating new arrays where possible.
- Favor functional programming patterns but allow mutable state when necessary for performance.
- Public API should be ergonomic and easy to use.
- Public API should be well documented with XML comments.
- Public API should follow elmish-friendly patterns where applicable.

## Building and Running

All library, test, benchmark, and visual-test projects target `net10.0`. The repository requires the .NET 11 SDK; `global.json` sets `11.0.101` as the minimum and rolls forward within .NET 11.

Repository projects use Central Package Management. Put package versions in `Directory.Packages.props`, not on `PackageReference` items. The template content under `src/Templates/Templates` stays self-contained with inline versions. `FSharp.Core` is pinned to `10.0.100` and referenced by F# projects through `src/Directory.Build.props`.

On Windows ARM64, run projects in x64 compatibility mode by passing `-r win-x64 --self-contained`:

```bash
dotnet run --project <project> -r win-x64 --self-contained
```

Use `-r win-x64 --self-contained` for `dotnet run` on Windows ARM64. `-r x64` is not a valid RID, and `-r win-x64` alone fails when no x64 .NET runtime is installed.

## Changelog Management

We follow https://github.com/ionide/KeepAChangelog guidelines

Changelog Format:

```markdown
# Changelog

## [Unreleased]

### Added

- Instanced draws inside a `beginEffect`/`endEffect` scope are now shaded by the user shader when it opts into instancing (raylib: `in mat4 instanceTransform;`; MonoGame: an `Instanced` technique reading `TEXCOORD1..4`). Effects that don't opt in keep the previous PBR-instanced fallback. Skinned + instanced remains unsupported. See `docs/shader-uniforms.md` → "Instancing (opt-in)".

## [1.0.0] - 2026.01.13

### Added

- Initial release
```

Each section may contain the following categories:

- Added
- Changed
- Deprecated
- Removed
- Fixed
- Security

When adding entries to the changelog, make sure to follow format and categories.

### Writing style

The changelog is written for **developers upgrading their version**, not as a development
journal. Keep these rules in mind:

1. **Concise and reader-focused.** Each entry is one bullet that says what changed and why a
   user cares — not how it's implemented internally. No internal module/file paths, no build/
   milestone/phase numbers (e.g. "B12", "Phase 3"), no section references (e.g. "§6.2"), and no
   "mirrors the canonical X" narration. A reader should understand the entry without reading the
   code.

2. **Group by user-facing concern, not by task.** One bullet per feature/fix area. If multiple
   commits touch the same subsystem (e.g. several shadow-pass fixes), collapse them into one
   bullet that names each fix briefly, rather than one bullet per commit.

3. **Only released code can be Changed or Fixed.** Features that have never shipped belong in
   `Added` — there is no prior version to change from or fix against. Design choices and
   implementation details of a new feature are part of its `Added` description, not separate
   `Fixed`/`Changed` entries. Use `Changed`/`Fixed` only for modifications to already-released
   behavior (and mark breakage with **Breaking:** or **Breaking (behavioral):**).

4. **Lead with the affected surface.** Bold-prefix each bullet with the area:
   `**MonoGame 3D:**`, `**Core:**`, `**Raylib:**`, `**MonoGame 2D:**`, etc. — so a reader can
   scan for their backend. Keep breaking changes at the top of their category.

5. **Plain language.** Describe the user-visible effect ("shadows render correctly on scaled
   objects"), not the code diff ("BoundingSphere.Transform now scales center and radius"). The
   reader wants to know what they'll observe, not what line changed.

## raylib-cs / F# Quirks

### DisableRuntimeMarshalling + void\* Bug

The raylib-cs uses `[<DisableRuntimeMarshalling>]`. This affects how `SetShaderValue` and similar FFI calls work:

- **DO NOT** pass raw `int`, `float32`, `Vector3` etc. directly as `void*` arguments. The runtime treats the value itself as a pointer address (e.g., passing `1` reads from address `0x1`, causing access violations).
- **ALWAYS** use `fixed + NativePtr.toVoidPtr` for scalar/vec3/vec4 uniforms:

```fsharp
let setShaderInt (shader: Shader) (loc: int) (value: int) =
    use p = fixed &value
    Raylib.SetShaderValue(shader, loc, NativePtr.toVoidPtr p, ShaderUniformDataType.Int)
```

- **EXCEPTION**: `SetShaderValueMatrix` takes `Matrix4x4` directly (not `void*`) — this works correctly.
- **EXCEPTION**: `Rlgl.SetUniform` (raw rlgl) also requires `fixed + NativePtr.toVoidPtr`.

### Matrix Conventions

#### System.Numerics vs raylib struct layout

`Matrix4x4` in System.Numerics stores rows contiguously in memory: `m00 m01 m02 m03 m10 m11 m12 m13 ...`

raylib's `rlMatrix` stores columns contiguously: `m0 m4 m8 m12 m1 m5 m9 m13 ...`

`rlMatrixToFloatV` reorders from raylib's struct layout to GLSL column-major order (fields m0→m1→m2→...→m15). This means:

- `SetShaderValueMatrix` and the batch's `glUniformMatrix4fv` both go through `rlMatrixToFloatV` — **they match**.
- Do NOT manually blit a `Matrix4x4` to float arrays — use `rlMatrixToFloatV` for correct conversion.

#### Vector4.Transform vs GLSL mat\*vec

- `Vector4.Transform(v, M)` computes `v * M^T` (transposed convention)
- GLSL `M * v` computes `M * v` (standard convention)
- These give **different results** on the same matrix. Do not mix them.
- For uniform passing, `SetShaderValueMatrix` handles conversion via `rlMatrixToFloatV` — this is correct regardless.

#### VP Matrix Capture

When capturing the View-Projection matrix for shadow mapping:

- **MUST** capture inside `BeginMode3D` using `Rlgl.GetMatrixModelview() * Rlgl.GetMatrixProjection()`
- This matches what the batch computes for `mvp` (for identity model transforms)
- Precomputing VP outside `BeginMode3D` or using `Matrix4x4.CreateLookAt * CreatePerspectiveFieldOfView` may produce different results due to raylib's internal matrix adjustments
