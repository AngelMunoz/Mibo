module Mibo.Core.Tests.AgentBridge

open System
open System.Diagnostics
open System.IO
open System.Net
open System.Net.Sockets
open System.Text
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Mibo.Elmish
open Mibo.Input

let request(port: int, requestText: string) =
  use client = new TcpClient()
  client.Connect(IPAddress.Loopback, port)
  use stream = client.GetStream()
  let bytes = Encoding.ASCII.GetBytes requestText
  stream.Write(bytes, 0, bytes.Length)
  stream.Flush()
  use reader = new StreamReader(stream, Encoding.UTF8)
  reader.ReadToEnd()

let splitResponse(response: string) =
  let separator = response.IndexOf("\r\n\r\n", StringComparison.Ordinal)

  if separator < 0 then
    failwith "The test response has no header separator."

  let head = response.Substring(0, separator)
  let body = response.Substring(separator + 4)
  let statusLine = head.Split([| "\r\n" |], StringSplitOptions.None).[0]
  statusLine, head, body

let hostHeader(port: int) = $"Host: 127.0.0.1:{port}"

let getRequest(port: int, path: string, includeAuth: bool, token: string) =
  let auth =
    if includeAuth then
      $"Authorization: Bearer {token}\r\n"
    else
      ""

  $"GET {path} HTTP/1.1\r\n{hostHeader port}\r\n{auth}Connection: close\r\n\r\n"

let postRequest(port: int, path: string) =
  $"POST {path} HTTP/1.1\r\n{hostHeader port}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"

let postAuthorizedRequest(port: int, path: string, token: string) =
  $"POST {path} HTTP/1.1\r\n{hostHeader port}\r\nAuthorization: Bearer {token}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"

let postJsonRequest
  (port: int, path: string, token: string, body: string)
  : string =
  let byteCount = Encoding.UTF8.GetByteCount body

  $"POST {path} HTTP/1.1\r\n{hostHeader port}\r\nAuthorization: Bearer {token}\r\nContent-Type: application/json\r\nContent-Length: {byteCount}\r\nConnection: close\r\n\r\n{body}"

let deleteDriverRequest(port: int, token: string, driverToken: string) =
  $"DELETE /driver HTTP/1.1\r\n{hostHeader port}\r\nAuthorization: Bearer {token}\r\nX-Driver-Token: {driverToken}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"

let createEmptyInput() : IInput =
  let keyboard = Event<KeyboardDelta>()
  let mouse = Event<MouseDelta>()
  let touch = Event<TouchDelta>()
  let gamepad = Event<GamepadDelta>()
  let connection = Event<GamepadConnection>()
  let gesture = Event<GestureDelta>()

  {
    new IInput with
      member _.Poll() = ()
      member _.SetMouseCapture _ = ()
      member _.IsKeyDown _ = false
      member _.IsMouseButtonDown _ = false
      member _.IsGamepadButtonDown(_, _) = false
      member _.KeyboardDelta = keyboard.Publish
      member _.MouseDelta = mouse.Publish
      member _.TouchDelta = touch.Publish
      member _.GamepadDelta = gamepad.Publish
      member _.GamepadConnection = connection.Publish
      member _.GestureDelta = gesture.Publish
  }

[<Tests>]
let agentOptionsTests =
  testList "Agent options validation use cases" [
    testCase "Default and explicit bridge options are accepted"
    <| fun _ ->
      Expect.isOk
        (AgentOptions.validate AgentOptions.defaults)
        "Default bridge options must be valid"

      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            StartPaused = true
            MaxPendingInputs = 1
            DriverLeaseSeconds = 1
      }

      Expect.isOk
        (AgentOptions.validate options)
        "Explicit valid bridge options must be accepted"

    testCase "One invalid configuration reports every failure with a message"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 70000
            MaxPendingInputs = 0
            DriverLeaseSeconds = 0
            ScreenshotRoot = ValueSome "   "
      }

      match AgentOptions.validate options with
      | Ok() -> failtest "Invalid bridge options must be rejected"
      | Error errors ->
        Expect.hasLength errors 4 "Each invalid option must be reported"

        for error in errors do
          Expect.isNotEmpty
            (AgentOptions.errorMessage error)
            "Each validation error must have a message"
  ]

[<Tests>]
let agentServerUseCaseTests =
  testList "Agent server use cases" [
    testCase
      "llms.txt is static and unauthenticated while other routes still authenticate"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()
      let port = server.Port
      let bare = request(port, getRequest(port, "/llms.txt", false, ""))
      let statusLine, head, body = splitResponse bare
      Expect.equal statusLine "HTTP/1.1 200 OK" "llms.txt must need no token"

      Expect.stringContains
        head
        "Content-Type: text/plain"
        "llms.txt must be plain text"

      Expect.stringContains
        body
        "Mibo Agent HTTP API"
        "llms.txt must describe the API"

      Expect.stringContains
        body
        "background task"
        "llms.txt must explain how to start the game as a background task"

      Expect.stringContains
        body
        "stdout"
        "llms.txt must explain how to read the token from stdout"

      Expect.stringContains
        body
        "AgentOptions.Log"
        "llms.txt must document the file sink option"

      Expect.isFalse
        (body.Contains(server.Token, StringComparison.Ordinal))
        "llms.txt must not expose the session token"

      Expect.isFalse
        (body.Contains(server.BaseUrl, StringComparison.Ordinal))
        "llms.txt must not expose the bound port"

      Expect.isFalse
        (body.Contains(server.ScreenshotRoot, StringComparison.Ordinal))
        "llms.txt must not expose the screenshot root"

      Expect.isFalse
        (body.Contains("test-backend", StringComparison.Ordinal))
        "llms.txt must not expose the backend name"

      Expect.isFalse
        (body.Contains("test-runtime", StringComparison.Ordinal))
        "llms.txt must not expose the runtime name"

      let protectedRequests = [
        getRequest(port, "/stats", false, "")
        getRequest(port, "/state", false, "")
        getRequest(port, "/screenshot", false, "")
        getRequest(port, "/events", false, "")
        postRequest(port, "/input")
        postRequest(port, "/pause")
        postRequest(port, "/resume")
        postRequest(port, "/step")
        postRequest(port, "/quit")
        postRequest(port, "/driver")
      ]

      for requestText in protectedRequests do
        let response = request(port, requestText)
        let statusLine, _, _ = splitResponse response

        Expect.equal
          statusLine
          "HTTP/1.1 401 Unauthorized"
          "Every route except llms.txt must require the session token."

      let authorized =
        request(port, getRequest(port, "/stats", true, server.Token))

      let statusLine, _, body = splitResponse authorized
      Expect.equal statusLine "HTTP/1.1 200 OK" "A valid token must open /stats"
      Expect.stringContains body "\"frame\"" "/stats must return JSON stats"

    testCase
      "Query decoding keeps percent, plus, UTF-8, duplicate, and range validation behavior"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()
      let port = server.Port
      let token = server.Token

      let statusOf path =
        let response = request(port, getRequest(port, path, true, token))

        let statusLine, _, _ = splitResponse response
        statusLine

      let postStatusOf path =
        let response = request(port, postAuthorizedRequest(port, path, token))

        let statusLine, _, _ = splitResponse response
        statusLine

      Expect.equal
        (postStatusOf "/step?frames=0")
        "HTTP/1.1 400 Bad Request"
        "An out-of-range frame count must be rejected"

      Expect.equal
        (postStatusOf "/step?frames=1&dt=0")
        "HTTP/1.1 400 Bad Request"
        "A zero delta must be rejected"

      Expect.equal
        (postStatusOf "/step?frames=1&dt=not-a-number")
        "HTTP/1.1 400 Bad Request"
        "A non-numeric delta must be rejected"

      Expect.equal
        (postStatusOf "/step?frames=1&frames=2")
        "HTTP/1.1 400 Bad Request"
        "A duplicate query parameter must be rejected"

      Expect.equal
        (postStatusOf "/step?frames=%ZZ")
        "HTTP/1.1 400 Bad Request"
        "An invalid percent escape must be rejected"

      Expect.equal
        (postStatusOf "/step?frames=%E2%82%AC")
        "HTTP/1.1 400 Bad Request"
        "A UTF-8 percent-encoded value must fail integer parsing"

      Expect.equal
        (statusOf "/screenshot?async=1")
        "HTTP/1.1 400 Bad Request"
        "An async screenshot without a path must be rejected"

      Expect.equal
        (statusOf "/screenshot?path=..%2Fescape.png&async=1")
        "HTTP/1.1 400 Bad Request"
        "A percent-encoded traversal must be rejected"

      Expect.equal
        (statusOf "/screenshot?path=frame+one.png&async=1")
        "HTTP/1.1 202 Accepted"
        "A plus sign must decode to a space in the screenshot path"

      Expect.equal
        (statusOf "/screenshot?path=frame%2Epng&async=1")
        "HTTP/1.1 202 Accepted"
        "A percent-encoded dot must decode in the screenshot path"

      Expect.equal
        (postStatusOf "/step?fr%61mes=1&async=true")
        "HTTP/1.1 202 Accepted"
        "A percent-encoded query key and boolean must decode"

    testCase
      "Server shutdown cancels a pending synchronous screenshot connection"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      let server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      try
        server.StartListening()

        let pending =
          Task.Run(fun () ->
            try
              request(
                server.Port,
                getRequest(server.Port, "/screenshot", true, server.Token)
              )
            with _ ->
              "")

        let ready =
          SpinWait.SpinUntil(
            (fun () -> server.PendingScreenshotCount = 1),
            TimeSpan.FromSeconds 10.0
          )

        Expect.isTrue
          ready
          "GET /screenshot must enqueue a waiter before Dispose"

        let watch = Stopwatch.StartNew()
        (server :> IDisposable).Dispose()
        watch.Stop()

        Expect.isTrue
          (watch.ElapsedMilliseconds < 10000L)
          "Dispose must not wait for the screenshot timeout"

        Expect.isTrue
          (pending.Wait 10000)
          "The pending connection must finish when the server shuts down"
      finally
        (server :> IDisposable).Dispose()

    testCase
      "Invalid startup input goes to the supplied log callback and leaves the bridge inactive"
    <| fun _ ->
      let savedAgent = Environment.GetEnvironmentVariable "MIBO_AGENT"
      let savedPort = Environment.GetEnvironmentVariable "MIBO_AGENT_PORT"

      try
        Environment.SetEnvironmentVariable("MIBO_AGENT", "1")
        Environment.SetEnvironmentVariable("MIBO_AGENT_PORT", "not-a-port")
        let messages = ResizeArray<AgentLogLevel * string>()

        let startup =
          AgentStartup.resolve
            (fun level message -> messages.Add(level, message))
            (ValueSome {
              Options = AgentOptions.defaults
              RequireFlag = true
            })

        Expect.isTrue
          startup.IsNone
          "Invalid startup input must leave the bridge inactive"

        Expect.isGreaterThan
          messages.Count
          0
          "Invalid startup input must reach the log callback"

        Expect.isTrue
          (messages
           |> Seq.exists(fun (level, message) ->
             level = AgentLogLevel.Error
             && message.Contains("MIBO_AGENT_PORT", StringComparison.Ordinal)))
          "The callback must receive an error that names the invalid environment value"
      finally
        Environment.SetEnvironmentVariable("MIBO_AGENT", savedAgent)
        Environment.SetEnvironmentVariable("MIBO_AGENT_PORT", savedPort)

    testCase
      "POST /input validates batches, enforces queue capacity, and updates held state"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            MaxPendingInputs = 1
            Log = ValueSome(fun _ _ -> ())
      }

      use overlay = InputOverlay.create(createEmptyInput(), 1)

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueSome overlay
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let invalid =
        request(
          server.Port,
          postJsonRequest(
            server.Port,
            "/input",
            server.Token,
            """{"type":"key_down","key":"NotARealKey"}"""
          )
        )

      let invalidStatus, _, _ = splitResponse invalid

      Expect.equal
        invalidStatus
        "HTTP/1.1 400 Bad Request"
        "Invalid key must 400"

      let accepted =
        request(
          server.Port,
          postJsonRequest(
            server.Port,
            "/input",
            server.Token,
            """{"type":"key_down","key":"Right"}"""
          )
        )

      let acceptedStatus, _, _ = splitResponse accepted

      Expect.equal
        acceptedStatus
        "HTTP/1.1 202 Accepted"
        "Valid input must be queued"

      let overflow =
        request(
          server.Port,
          postJsonRequest(
            server.Port,
            "/input",
            server.Token,
            """{"type":"key_down","key":"Left"}"""
          )
        )

      let overflowStatus, _, _ = splitResponse overflow

      Expect.equal
        overflowStatus
        "HTTP/1.1 429 Too Many Requests"
        "Full queue must reject with 429"

      overlay.Poll()

      Expect.isTrue
        (overlay.IsKeyDown KeyCode.Right)
        "Queued key_down must appear held after Poll"

    testCase
      "POST /pause, /resume, and /step deliver control messages and step results"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let pauseStatus, _, _ =
        request(
          server.Port,
          postAuthorizedRequest(server.Port, "/pause", server.Token)
        )
        |> splitResponse

      let resumeStatus, _, _ =
        request(
          server.Port,
          postAuthorizedRequest(server.Port, "/resume", server.Token)
        )
        |> splitResponse

      Expect.equal pauseStatus "HTTP/1.1 202 Accepted" "pause must accept"
      Expect.equal resumeStatus "HTTP/1.1 202 Accepted" "resume must accept"

      match server.TryDequeueControl() with
      | ValueSome AgentControlMsg.Pause -> ()
      | other -> failtest $"Expected Pause, got {other}"

      match server.TryDequeueControl() with
      | ValueSome AgentControlMsg.Resume -> ()
      | other -> failtest $"Expected Resume, got {other}"

      let stepTask =
        Task.Run(fun () ->
          request(
            server.Port,
            postAuthorizedRequest(
              server.Port,
              "/step?frames=2&dt=0.016",
              server.Token
            )
          ))

      let mutable stepReq = ValueNone

      let dequeued =
        SpinWait.SpinUntil(
          (fun () ->
            match server.TryDequeueControl() with
            | ValueSome(AgentControlMsg.Step req) ->
              stepReq <- ValueSome req
              true
            | _ -> false),
          TimeSpan.FromSeconds 10.0
        )

      Expect.isTrue dequeued "POST /step did not enqueue a step request"

      match stepReq with
      | ValueNone -> failtest "POST /step did not enqueue a step request"
      | ValueSome req ->
        server.CompleteStep {
          Request = req
          Frame = 2L
          StepsExecuted = 2
          ShouldQuit = false
          TotalTime = TimeSpan.FromMilliseconds 32.0
          Paused = true
        }

        Expect.isTrue (stepTask.Wait 10000) "step response must complete"
        let stepStatus, _, stepBody = splitResponse stepTask.Result
        Expect.equal stepStatus "HTTP/1.1 200 OK" "step must succeed"

        Expect.stringContains
          stepBody
          "\"stepsExecuted\":2"
          "step response must report executed frames"

    testCase "Driver lease blocks competing writers until released"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let claimStatus, _, claimBody =
        request(
          server.Port,
          postAuthorizedRequest(server.Port, "/driver", server.Token)
        )
        |> splitResponse

      Expect.equal claimStatus "HTTP/1.1 200 OK" "driver claim must succeed"
      use doc = JsonDocument.Parse claimBody
      let driverToken = doc.RootElement.GetProperty("driverToken").GetString()

      let blockedStatus, _, blockedBody =
        request(
          server.Port,
          postAuthorizedRequest(server.Port, "/pause", server.Token)
        )
        |> splitResponse

      Expect.equal
        blockedStatus
        "HTTP/1.1 409 Conflict"
        "competing writer must get 409"

      Expect.stringContains
        blockedBody
        "driver_locked"
        "competing writer must report driver_locked"

      let releaseStatus, _, _ =
        request(
          server.Port,
          deleteDriverRequest(server.Port, server.Token, driverToken)
        )
        |> splitResponse

      Expect.equal releaseStatus "HTTP/1.1 200 OK" "driver release must succeed"

      let afterStatus, _, _ =
        request(
          server.Port,
          postAuthorizedRequest(server.Port, "/pause", server.Token)
        )
        |> splitResponse

      Expect.equal
        afterStatus
        "HTTP/1.1 202 Accepted"
        "writes must succeed after lease release"

    testCase "GET /screenshot returns an HTTP error when capture fails"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let shotTask =
        Task.Run(fun () ->
          request(
            server.Port,
            getRequest(server.Port, "/screenshot", true, server.Token)
          ))

      let batch = ResizeArray<ScreenshotWaiter>()

      let drained =
        SpinWait.SpinUntil(
          (fun () -> server.DrainScreenshotWaiters batch > 0),
          TimeSpan.FromSeconds 10.0
        )

      Expect.isTrue drained "GET /screenshot must enqueue a waiter"
      server.FailScreenshots(batch, "capture_failed")
      Expect.isTrue (shotTask.Wait 10000) "screenshot response must complete"
      let shotStatus, _, shotBody = splitResponse shotTask.Result

      Expect.equal
        shotStatus
        "HTTP/1.1 500 Internal Server Error"
        "failed screenshot must return 500"

      Expect.stringContains
        shotBody
        "screenshot_failed"
        "error response must report screenshot_failed"

    testCase
      "GET /state returns 409 state_disabled when no serializer is registered"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = false
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let statusLine, _, body =
        request(
          server.Port,
          getRequest(server.Port, "/state", true, server.Token)
        )
        |> splitResponse

      Expect.equal
        statusLine
        "HTTP/1.1 409 Conflict"
        "disabled /state must return 409"

      Expect.stringContains
        body
        "state_disabled"
        "error response must report state_disabled"

    testCase
      "GET /state returns serialized text and X-Mibo-Frame for concurrent waiters"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = true
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let firstTask =
        Task.Run(fun () ->
          request(
            server.Port,
            getRequest(server.Port, "/state", true, server.Token)
          ))

      let secondTask =
        Task.Run(fun () ->
          request(
            server.Port,
            getRequest(server.Port, "/state", true, server.Token)
          ))

      let bothWaiting =
        SpinWait.SpinUntil(
          (fun () -> server.PendingStateWaiterCount = 2),
          TimeSpan.FromSeconds 10.0
        )

      Expect.isTrue
        bothWaiting
        "Both GET /state requests must join the single pending state slot"

      server.CompleteState("{\"hp\":80,\"wave\":3}", 42L)

      Expect.isTrue (firstTask.Wait 10000) "first /state response must complete"

      Expect.isTrue
        (secondTask.Wait 10000)
        "second /state response must complete"

      for response in [ firstTask.Result; secondTask.Result ] do
        let statusLine, head, body = splitResponse response
        Expect.equal statusLine "HTTP/1.1 200 OK" "/state must return 200"

        Expect.stringContains
          head
          "Content-Type: text/plain; charset=utf-8"
          "/state must return text/plain UTF-8"

        Expect.stringContains
          head
          "X-Mibo-Frame: 42"
          "/state must include X-Mibo-Frame"

        Expect.equal body "{\"hp\":80,\"wave\":3}" "/state body must match"

    testCase "GET /state returns 500 state_failed when serializer fails"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer(
          {
            Options = options
            Overlay = ValueNone
            HasState = true
            Backend = "test-backend"
            Runtime = "test-runtime"
          }
        )

      server.StartListening()

      let stateTask =
        Task.Run(fun () ->
          request(
            server.Port,
            getRequest(server.Port, "/state", true, server.Token)
          ))

      let hasPending =
        SpinWait.SpinUntil(
          (fun () -> server.HasPendingState),
          TimeSpan.FromSeconds 10.0
        )

      Expect.isTrue hasPending "GET /state must set the pending state slot"

      server.FailState "boom"
      Expect.isTrue (stateTask.Wait 10000) "/state error response must complete"
      let statusLine, _, body = splitResponse stateTask.Result

      Expect.equal
        statusLine
        "HTTP/1.1 500 Internal Server Error"
        "failed /state must return 500"

      Expect.stringContains
        body
        "state_failed"
        "error response must report state_failed"

    testCase "GET /state returns 500 state_failed when serializer returns null"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use server =
        new AgentServer {
          Options = options
          Overlay = ValueNone
          HasState = true
          Backend = "test-backend"
          Runtime = "test-runtime"
        }

      server.StartListening()

      let stateTask =
        Task.Run(fun () ->
          request(
            server.Port,
            getRequest(server.Port, "/state", true, server.Token)
          ))

      let hasPending =
        SpinWait.SpinUntil(
          (fun () -> server.HasPendingState),
          TimeSpan.FromSeconds 10.0
        )

      Expect.isTrue hasPending "GET /state must set the pending state slot"

      server.CompleteState(Unchecked.defaultof<string>, 42L)
      Expect.isTrue (stateTask.Wait 10000) "/state error response must complete"
      let statusLine, _, body = splitResponse stateTask.Result

      Expect.equal
        statusLine
        "HTTP/1.1 500 Internal Server Error"
        "null /state must return 500"

      Expect.stringContains
        body
        "state_failed"
        "error response must report state_failed"

    testCase
      "POST /input accepts mouse_move_delta and advances synthetic position by relative deltas"
    <| fun _ ->
      let options = {
        AgentOptions.defaults with
            Port = ValueSome 0
            Log = ValueSome(fun _ _ -> ())
      }

      use overlay = InputOverlay.create(createEmptyInput(), 8)
      let deltas = ResizeArray<MouseDelta>()
      use _sub = overlay.MouseDelta.Subscribe(fun d -> deltas.Add d)

      use server =
        new AgentServer {
          Options = options
          Overlay = ValueSome overlay
          HasState = false
          Backend = "test-backend"
          Runtime = "test-runtime"
        }

      server.StartListening()

      let invalidStatus, _, _ =
        request(
          server.Port,
          postJsonRequest(
            server.Port,
            "/input",
            server.Token,
            """{"type":"mouse_move_delta","dx":10}"""
          )
        )
        |> splitResponse

      Expect.equal
        invalidStatus
        "HTTP/1.1 400 Bad Request"
        "missing dy must be rejected"

      let acceptedStatus, _, _ =
        request(
          server.Port,
          postJsonRequest(
            server.Port,
            "/input",
            server.Token,
            """[{"type":"mouse_move_delta","dx":15,"dy":-5},{"type":"mouse_move_delta","dx":-3,"dy":8}]"""
          )
        )
        |> splitResponse

      Expect.equal
        acceptedStatus
        "HTTP/1.1 202 Accepted"
        "valid mouse_move_delta batch must be accepted"

      overlay.Poll()
      Expect.equal deltas.Count 2 "both relative moves must emit deltas"

      Expect.equal
        deltas[0].PositionDelta
        (System.Numerics.Vector2(15f, -5f))
        "first delta must match dx/dy"

      Expect.equal
        deltas[0].Position
        (System.Numerics.Vector2(15f, -5f))
        "first position must advance from zero"

      Expect.equal
        deltas[1].PositionDelta
        (System.Numerics.Vector2(-3f, 8f))
        "second delta must match dx/dy"

      Expect.equal
        deltas[1].Position
        (System.Numerics.Vector2(12f, 3f))
        "second position must accumulate relative deltas"

    testCase
      "InputOverlay.createWithScrollScale scales synthetic mouse_scroll and normalizes invalid scales"
    <| fun _ ->
      let scaledDeltas = ResizeArray<MouseDelta>()

      use scaled =
        InputOverlay.createWithScrollScale(createEmptyInput(), 4, 120f)

      use _sub1 = scaled.MouseDelta.Subscribe(fun d -> scaledDeltas.Add d)

      Expect.isTrue
        (scaled.TryEnqueue [| InputOverlayOp.MouseScroll(0.5f, -1f) |])
        "enqueue must succeed"

      scaled.Poll()
      Expect.equal scaledDeltas.Count 1 "scroll must emit one delta"

      Expect.equal
        scaledDeltas[0].ScrollDelta
        -120f
        "vertical scroll must scale by 120"

      Expect.equal
        scaledDeltas[0].ScrollDeltaV
        (System.Numerics.Vector2(60f, -120f))
        "scroll vector must scale both axes by 120"

      let fallbackDeltas = ResizeArray<MouseDelta>()

      use fallback =
        InputOverlay.createWithScrollScale(createEmptyInput(), 4, 0f)

      use _sub2 = fallback.MouseDelta.Subscribe(fun d -> fallbackDeltas.Add d)

      Expect.isTrue
        (fallback.TryEnqueue [| InputOverlayOp.MouseScroll(1f, 2f) |])
        "enqueue must succeed"

      fallback.Poll()

      Expect.equal
        fallbackDeltas[0].ScrollDelta
        2f
        "non-positive scale must fall back to 1"

      let nanDeltas = ResizeArray<MouseDelta>()

      use nanOverlay =
        InputOverlay.createWithScrollScale(createEmptyInput(), 4, nanf)

      use _sub3 = nanOverlay.MouseDelta.Subscribe(fun d -> nanDeltas.Add d)

      Expect.isTrue
        (nanOverlay.TryEnqueue [| InputOverlayOp.MouseScroll(0f, 3f) |])
        "enqueue must succeed"

      nanOverlay.Poll()
      Expect.equal nanDeltas[0].ScrollDelta 3f "NaN scale must fall back to 1"

      let hardwareMouse = Event<MouseDelta>()

      let rawInput =
        let keyboard = Event<KeyboardDelta>()
        let touch = Event<TouchDelta>()
        let gamepad = Event<GamepadDelta>()
        let connection = Event<GamepadConnection>()
        let gesture = Event<GestureDelta>()

        {
          new IInput with
            member _.Poll() = ()
            member _.SetMouseCapture _ = ()
            member _.IsKeyDown _ = false
            member _.IsMouseButtonDown _ = false
            member _.IsGamepadButtonDown(_, _) = false
            member _.KeyboardDelta = keyboard.Publish
            member _.MouseDelta = hardwareMouse.Publish
            member _.TouchDelta = touch.Publish
            member _.GamepadDelta = gamepad.Publish
            member _.GamepadConnection = connection.Publish
            member _.GestureDelta = gesture.Publish
        }

      let forwarded = ResizeArray<MouseDelta>()
      use hwOverlay = InputOverlay.createWithScrollScale(rawInput, 4, 120f)
      use _sub4 = hwOverlay.MouseDelta.Subscribe(fun d -> forwarded.Add d)

      hardwareMouse.Trigger {
        Position = System.Numerics.Vector2.Zero
        PositionDelta = System.Numerics.Vector2.Zero
        Buttons = {
          Pressed = Array.empty<MouseButtonCode>
          Released = Array.empty<MouseButtonCode>
        }
        ScrollDelta = 120f
        ScrollDeltaV = System.Numerics.Vector2(0f, 120f)
      }

      Expect.equal
        forwarded[0].ScrollDelta
        120f
        "hardware scroll delta must pass through unchanged"
  ]
