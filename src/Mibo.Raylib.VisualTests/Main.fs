module Mibo.Raylib.VisualTests.Main

open System
open Expecto
open Raylib_cs
open Mibo.VisualTests

[<EntryPoint; STAThread>]
let main argv =
  let config: MainThreadGpuConfig<RaylibGpuContext> = {
    Init = RaylibHarness.init
    Cleanup = RaylibHarness.cleanup
    PollEvents = fun _ -> Raylib.PollInputEvents()
    Timeout = MainThreadGpuDispatcher.defaultTimeout
  }

  MainThreadGpuDispatcher.runOnMainThread(
    config,
    fun dispatcher ->
      Tests.runTestsWithCLIArgs [] argv (VisualSmokeTests.tests dispatcher)
  )
