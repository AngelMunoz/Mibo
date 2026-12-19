module Mibo.Core.Tests.AgentBridge

open System
open System.Diagnostics
open System.IO
open System.Net
open System.Net.Sockets
open System.Text
open System.Threading
open System.Threading.Tasks
open Expecto
open Mibo.Elmish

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

        Thread.Sleep 150
        let watch = Stopwatch.StartNew()
        (server :> IDisposable).Dispose()
        watch.Stop()

        Expect.isTrue
          (watch.ElapsedMilliseconds < 2000L)
          "Dispose must not wait for the screenshot timeout"

        Expect.isTrue
          (pending.Wait 2000)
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
  ]
