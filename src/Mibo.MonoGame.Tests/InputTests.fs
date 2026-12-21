module Mibo.MonoGame.Tests.Input

open Expecto
open Mibo.Input

[<Tests>]
let inputTests =
  testList "MonoGame captured mouse delta reset" [
    test "first active captured poll swallows initial coordinate jump" {
      let step =
        InputPolling.resolveMouseStep {
          CurrX = 640
          CurrY = 360
          PrevX = 0
          PrevY = 0
          Width = 1280
          Height = 720
          IsCapturedActive = true
          NeedsReset = true
        }

      Expect.equal step.DeltaX 0 "initial X delta must be zero"
      Expect.equal step.DeltaY 0 "initial Y delta must be zero"
      Expect.equal step.NewPrevX 640 "baseline X updates to current cursor"
      Expect.equal step.NewPrevY 360 "baseline Y updates to current cursor"
      Expect.isFalse step.ShouldRecenter "center cursor must not recenter"
      Expect.isFalse step.NextNeedsReset "reset clears after baseline sync"
    }

    test "first active captured poll near edge recenters with zero delta" {
      let step =
        InputPolling.resolveMouseStep {
          CurrX = 10
          CurrY = 12
          PrevX = 640
          PrevY = 360
          Width = 1280
          Height = 720
          IsCapturedActive = true
          NeedsReset = true
        }

      Expect.equal step.DeltaX 0 "initial X delta near edge must be zero"
      Expect.equal step.DeltaY 0 "initial Y delta near edge must be zero"
      Expect.isTrue step.ShouldRecenter "near-edge cursor must recenter"
      Expect.equal step.NewPrevX 640 "baseline X updates to center"
      Expect.equal step.NewPrevY 360 "baseline Y updates to center"
      Expect.isFalse step.NextNeedsReset "reset clears after recenter"
    }

    test "steady-state captured poll reports real movement deltas" {
      let step =
        InputPolling.resolveMouseStep {
          CurrX = 652
          CurrY = 355
          PrevX = 640
          PrevY = 360
          Width = 1280
          Height = 720
          IsCapturedActive = true
          NeedsReset = false
        }

      Expect.equal step.DeltaX 12 "X delta matches movement"
      Expect.equal step.DeltaY -5 "Y delta matches movement"
      Expect.isFalse step.ShouldRecenter "interior cursor must not recenter"
      Expect.isFalse step.NextNeedsReset "steady state keeps reset cleared"
    }

    test "inactive or free poll arms reset for next captured frame" {
      let inactive =
        InputPolling.resolveMouseStep {
          CurrX = 900
          CurrY = 500
          PrevX = 640
          PrevY = 360
          Width = 1280
          Height = 720
          IsCapturedActive = false
          NeedsReset = false
        }

      Expect.equal inactive.DeltaX 260 "free/inactive poll keeps raw X delta"
      Expect.equal inactive.DeltaY 140 "free/inactive poll keeps raw Y delta"
      Expect.isTrue inactive.NextNeedsReset "re-arms reset for next capture"

      let resumed =
        InputPolling.resolveMouseStep {
          CurrX = 640
          CurrY = 360
          PrevX = 900
          PrevY = 500
          Width = 1280
          Height = 720
          IsCapturedActive = true
          NeedsReset = inactive.NextNeedsReset
        }

      Expect.equal resumed.DeltaX 0 "resume poll swallows X jump"
      Expect.equal resumed.DeltaY 0 "resume poll swallows Y jump"
      Expect.isFalse resumed.NextNeedsReset "reset clears after resume sync"
    }
  ]
