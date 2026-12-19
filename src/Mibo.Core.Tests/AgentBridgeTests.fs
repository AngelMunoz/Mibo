module Mibo.Core.Tests.AgentBridge

open Expecto
open Mibo.Elmish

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
