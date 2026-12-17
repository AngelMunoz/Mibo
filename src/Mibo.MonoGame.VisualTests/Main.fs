module Mibo.MonoGame.VisualTests.Main

open System
open Expecto
open Mibo.VisualTests

[<EntryPoint; STAThread>]
let main argv =
  let config: MainThreadGpuConfig<MonoGameGpuContext> = {
    Init = MonoGameHarness.init
    Cleanup = MonoGameHarness.cleanup
    PollEvents = ignore
    Timeout = MainThreadGpuDispatcher.defaultTimeout
  }

  MainThreadGpuDispatcher.runOnMainThread(
    config,
    fun dispatcher ->
      Tests.runTestsWithCLIArgs [] argv (VisualSmokeTests.tests dispatcher)
  )
