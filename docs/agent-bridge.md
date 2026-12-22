# Agent bridge

Mibo can expose a running game to a local agent over an authenticated loopback HTTP API. The bridge is opt-in. It adds no package dependency and no game-specific state type.

## Enable the bridge

Raylib or MonoGame MVU:

```fsharp
let program =
  Program.mkProgram init update
  |> Program.withInput
  |> Program.withRenderer(fun () -> Renderer2D.create view)
#if DEBUG
  |> Program.withAgent
#endif

let game = new MiboGame<Model, Msg>(program |> MonoGameProgram.ofProgram)
game.Run()
```

Adaptive hosts use `AdaptiveProgram.withAgent` and `AdaptiveMonoGameProgram.ofProgram`. Apply the builder before the MonoGame wrapper.

`withAgent` starts the bridge only with `--agent` or `MIBO_AGENT=1` or `true`. A Debug build without the flag opens no socket. Use `#if DEBUG` to keep the call out of Release builds.

Use `withAgentOptions` to start the bridge directly with explicit options. It ignores activation flags:

```fsharp
let options = {
  AgentOptions.defaults with
      Port = ValueSome 0
      StartPaused = true
}

let program =
  Program.mkProgram init update
  |> Program.withAgentOptions options
```

## Flags and defaults

| Flag | Environment | Default | Meaning |
| --- | --- | --- | --- |
| `--agent` | `MIBO_AGENT=1` or `true` | off | Activation for `withAgent`. |
| `--agent-port <n>` | `MIBO_AGENT_PORT` | 17420 with fallback | `0` is an OS-assigned port. A pinned busy port fails startup. The default port falls back to an OS-assigned port. |
| `--agent-paused` | `MIBO_AGENT_PAUSED=1` | false | Start paused. The host still draws and serves HTTP. |
| `--agent-verbose` | `MIBO_AGENT_VERBOSE=1` | false | Log each request line and status at Debug level. |
| `--agent-hidden` | `MIBO_AGENT_HIDDEN=1` | false | Raylib only. Start with `ConfigFlags.HiddenWindow`. |

Command-line values win over environment values. `AgentOptions.defaults` sets `Port = ValueNone`, `StartPaused = false`, `ScreenshotRoot = ValueNone`, `MaxPendingInputs = 256`, `DriverLeaseSeconds = 30`, `Verbose = false`, and `Log = ValueNone`.

The startup line prints the bound URL and the per-run token:

```text
[Mibo.Agent] Listening on http://127.0.0.1:17420 token=<32 hex> (docs: /llms.txt)
```

The bridge sends the startup line through `AgentOptions.Log`. With `ValueNone`, the default console sink writes Info and Debug to standard output and Warning and Error to standard error. A custom sink is called from several HTTP threads, so it must be thread-safe. The bridge ignores exceptions from the sink. Hosts pass their own startup log callback, so invalid startup input goes to the host output and never throws; the bridge stays inactive.

Read `/llms.txt` without a token for the API guide. Every other route needs the token. Logs other than the startup line do not repeat the session token. Custom `Log` sinks use qualified values such as `AgentLogLevel.Info`. `withAgentOptions` uses its options directly; `AgentOptions.Port` is `int voption`.

When the game runs without an agent-readable token, the user can stop it and let the agent start the game as a background task with stdout captured. The agent can then read the token from the startup line. Alternatively, pass `AgentOptions.Log` a file sink that writes the startup line to a file readable only by the current user, outside the repository. Do not share or commit that file.

## Endpoints

Every request except `GET /llms.txt` needs `Authorization: Bearer <token>` or `X-Agent-Token: <token>`. Send exactly one auth header. Every request also needs `Host: 127.0.0.1:<port>` or `Host: localhost:<port>` and no `Origin` header.

| Method and path | Result |
| --- | --- |
| `GET /llms.txt` | Static plain-text API guide. Needs no token and contains no token, statistics, or host state. |
| `GET /stats` | JSON with `frame`, `totalTimeMs`, `paused`, `width`, `height`, `stepInFlight`, and `profiler`. |
| `GET /state` | `text/plain; charset=utf-8` body from the caller-supplied `withAgentState` serializer, with `X-Mibo-Frame`. Returns 409 `state_disabled` when no serializer is registered. |
| `GET /screenshot` | `image/png` bytes. Add `?path=frame.png` to save under the screenshot root and get JSON. |
| `GET /events` | Server-sent events: `step`, `screenshot`, and `crash`. |
| `POST /input` | JSON input object or array. Returns 202 after queueing. |
| `POST /pause`, `POST /resume` | Set paused state. Return 202. |
| `POST /step?frames=N&dt=S` | Advance up to `N` host frames and reply after the final draw. |
| `POST /quit` | Stop the game. Returns 202. |
| `POST /driver`, `DELETE /driver` | Claim or release the optional driver lease. |

Errors use one object: `{"ok":false,"error":"<code>","message":"<text>"}`.

`/step` accepts `frames` from 1 to 600 and finite `dt` in `(0, 1.0]` seconds. The defaults are `frames=1` and `dt=1/60`. `stepsExecuted` reports the host frames that actually ran. With `withFixedStep`, one host frame can run zero or many fixed updates; the fixed-step accumulator can carry across calls. `frame` counts completed host simulation frames. Paused draws do not advance `frame` or `totalTimeMs`.

The HTTP subset is small. Use HTTP/1.1 with one request per connection. The server closes each connection after a response. It does not support chunked bodies, `CONNECT`, or keep-alive. `POST /input` and JSON bodies require `Content-Type: application/json`. A valid `Expect: 100-continue` request gets a `100 Continue` response.

## Input

Keyboard, mouse, and gamepad input merge with hardware input. A held query returns `hardware OR synthetic`. `release_all` clears only synthetic state. Gamepad slots are hardware slots `0..3`.

`POST /input` accepts one operation or an array:

```json
{"type":"key_down","key":"Right"}
{"type":"key_up","key":"Right"}
{"type":"key_tap","key":"Space"}
{"type":"mouse_move","x":400,"y":300}
{"type":"mouse_move_delta","dx":20,"dy":-10}
{"type":"mouse_down","button":"left"}
{"type":"mouse_up","button":"left"}
{"type":"mouse_click","button":"left","x":400,"y":300}
{"type":"mouse_scroll","x":0,"y":1}
{"type":"gamepad_down","slot":0,"button":"FaceDown"}
{"type":"gamepad_up","slot":0,"button":"FaceDown"}
{"type":"gamepad_axis","slot":0,"leftX":1.0,"leftY":0.0}
{"type":"release_all"}
```

A key tap or mouse click schedules its release for the next input poll. A later explicit hold cancels that release. A batch is validated before it enters the queue. Invalid input returns 400 and a full queue returns 429.

`mouse_move_delta` advances the synthetic mouse position by `(dx, dy)` and emits that delta directly, avoiding cumulative coordinate tracking in 3D camera tests. `mouse_scroll` uses normalized wheel notch units (`1` per notch on both Raylib and MonoGame; MonoGame scales synthetic scroll deltas to `120` per notch internally, while hardware `IInput` scroll deltas remain unchanged).

Names ignore case. The valid key names are the `KeyCode` case names, digit aliases `0..9`, and `Esc`. Mouse names are the `MouseButtonCode` case names. Gamepad names are the `GamepadButtonCode` case names plus `A`, `B`, `X`, and `Y`.

## State inspection

Register a caller-supplied serializer with `Program.withAgentState` (MVU, `'Model -> string`) or `AdaptiveProgram.withAgentState` (Adaptive, `'Frame -> string`). Mibo does not bundle a serializer (for example, for F# discriminated unions). Pass any function that returns plain text or JSON (for example using `FSharp.SystemTextJson`, `Thoth.Json`, `Utf8JsonWriter`, or string interpolation).

```fsharp
let program =
  Program.mkProgram init update
#if DEBUG
  |> Program.withAgent
  |> Program.withAgentState(fun model -> $"hp={model.Hp} wave={model.Wave}")
#endif
```

Call order relative to `withAgent` or `withAgentOptions` does not matter. The host calls the serializer on the game thread only while a `GET /state` request is waiting. Frames with no waiting `GET /state` request do not run the serializer. All concurrent waiting requests share one snapshot per frame. The response uses `text/plain; charset=utf-8` and includes `X-Mibo-Frame`.

If no serializer is registered, `GET /state` returns 409 `state_disabled`. If the serializer throws, the host logs the error, returns 500 `state_failed` to the waiting requests, and keeps the game running.

## Screenshots

`GET /screenshot` captures once per frame for all waiting requests. The response has `X-Mibo-Frame`, `X-Mibo-Width`, and `X-Mibo-Height`. `?path=` writes a PNG under the screenshot root and returns its canonical path. The default root is under the system temp directory with one directory per process; set `AgentOptions.ScreenshotRoot` to choose another root.

Paths must be simple relative paths ending in `.png`. The server rejects traversal, absolute paths, drive and UNC paths, alternate data streams, trailing dots or spaces, reserved device names, and reparse points. File writes run off the game thread.

The profiler screenshot request and agent screenshot requests share one capture. When both fire on the same frame, the profiler file write still runs synchronously on the game thread. A screenshot request also works when no profiler is registered.

`async=1` is available for steps and for screenshots with `?path=`. It returns 202 and publishes a completion event on `/events`. Events are best effort. Use the default synchronous calls when the caller must receive the result.

## Vulkan screenshots

On MonoGame Vulkan, agent and profiler screenshots use an offscreen `RenderTarget2D` with a `Depth24` buffer. The host draws the scene into the target, blits it to the backbuffer, reads it with `GetData`, and encodes the PNG. `Renderer2D` and the 3D forward pipeline keep the target across camera, shadow, immediate, and post-process passes. DesktopGL and DX12 keep the existing back-buffer readback.

This path is active when the agent or profiler is active. Direct calls to `MonoGameDiagnostics.captureScreenshot` do not use it. The workaround covers `Renderer2D` and the default 3D forward pipeline.

## Driver lease

Reads and screenshots stay available to every authenticated client. To reserve control writes, call `POST /driver`. The response contains `driverToken` and `ttlSeconds`. Send `X-Driver-Token` on control and input requests while the lease is active. A second writer gets 409 `driver_locked`.

The lease expires after `DriverLeaseSeconds` of no valid control or input write. `DELETE /driver` releases it. A read does not refresh the lease.

## Security and limits

The server binds `127.0.0.1` only. It uses a 128-bit random session token and compares it in fixed time. `/llms.txt` is static and unauthenticated; it contains no token, statistics, or host state. All other routes require the session token. The server rejects any `Origin` header and sends no CORS headers. It applies header, body, path, queue, waiter, SSE, and connection limits.

The token protects against web pages, not against another process that runs as the same user and can read the game's terminal output or a file sink. Do not expose the port through a proxy.

The bridge has no AOT publish gate. Its JSON handling is manual and reflection-free.

## MonoGame notes

MonoGame MVU hosts take `MonoGameProgram`; apply `withAgent` before `MonoGameProgram.ofProgram`. MonoGame Adaptive hosts take `AdaptiveMonoGameProgram`; apply `withAgent` before `AdaptiveMonoGameProgram.ofProgram`.

The bridge does not hide MonoGame windows. `--agent-hidden` (and `GameConfig.withHidden` / `GameConfig.Hidden`) applies to Raylib only; MonoGame ignores `Hidden`. A paused MonoGame frame still calls `SyncBackBuffer`; screenshots are captured before Present.
