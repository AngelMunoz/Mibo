module Mibo.Core.Tests.Audio

open Expecto
open Mibo.Audio

[<Tests>]
let tests =
  testList "Audio" [

    testList "Voice" [
      testCase "center is full volume, centered, normal pitch"
      <| fun _ ->
        Expect.equal
          Voice.center
          {
            Volume = 1.0f
            Pan = 0.0f
            Pitch = 1.0f
          }
          "default voice"

      testCase "ofVolume keeps center pan and pitch"
      <| fun _ ->
        Expect.equal
          (Voice.ofVolume 0.5f)
          {
            Volume = 0.5f
            Pan = 0.0f
            Pitch = 1.0f
          }
          "volume voice"

      testCase "clamp keeps an in-range voice untouched"
      <| fun _ ->
        let voice = {
          Volume = 0.4f
          Pan = -0.7f
          Pitch = 1.5f
        }

        Expect.equal (Voice.clamp voice) voice "in-range voice unchanged"

      testCase "clamp pulls volume into 0..1"
      <| fun _ ->
        Expect.equal
          (Voice.clamp { Voice.center with Volume = 1.2f }).Volume
          1.0f
          "high volume"

        Expect.equal
          (Voice.clamp { Voice.center with Volume = -0.5f }).Volume
          0.0f
          "negative volume"

      testCase "clamp pulls pan into -1..1"
      <| fun _ ->
        Expect.equal
          (Voice.clamp { Voice.center with Pan = 3.0f }).Pan
          1.0f
          "hard right"

        Expect.equal
          (Voice.clamp { Voice.center with Pan = -3.0f }).Pan
          -1.0f
          "hard left"

      testCase "clamp pulls pitch into the one-octave range"
      <| fun _ ->
        Expect.equal
          (Voice.clamp { Voice.center with Pitch = 4.0f }).Pitch
          2.0f
          "double speed cap"

        Expect.equal
          (Voice.clamp { Voice.center with Pitch = 0.1f }).Pitch
          0.5f
          "half speed cap"

        Expect.equal
          (Voice.clamp { Voice.center with Pitch = 0.0f }).Pitch
          0.5f
          "zero pitch clamps up"
    ]

    testList "Attenuation2D" [
      testCase "source on the listener is full volume and centered"
      <| fun _ ->
        let voice = Attenuation2D.compute (0.0f, 0.0f, 0.0f) (0.0f, 0.0f) 100.0f

        Expect.equal voice.Volume 1.0f "full volume at zero distance"
        Expect.equal voice.Pan 0.0f "centered at zero distance"
        Expect.equal voice.Pitch 1.0f "pitch untouched"

      testCase "volume falls to zero at max distance"
      <| fun _ ->
        let voice =
          Attenuation2D.compute (0.0f, 0.0f, 0.0f) (100.0f, 0.0f) 100.0f

        Expect.equal voice.Volume 0.0f "silent at max distance"

      testCase "volume is half at half distance"
      <| fun _ ->
        let voice =
          Attenuation2D.compute (0.0f, 0.0f, 0.0f) (50.0f, 0.0f) 100.0f

        Expect.floatClose
          Accuracy.medium
          (float voice.Volume)
          0.5
          "linear falloff"

      testCase "source straight ahead when facing +X is centered"
      <| fun _ ->
        let voice =
          Attenuation2D.compute (0.0f, 0.0f, 0.0f) (80.0f, 0.0f) 100.0f

        Expect.floatClose
          Accuracy.medium
          (float voice.Pan)
          0.0
          "dead ahead is centered"

      testCase "source on the listener's right pans right"
      <| fun _ ->
        // Facing +X with screen coordinates (Y down): a source at +Y is on
        // the listener's right.
        let voice =
          Attenuation2D.compute (0.0f, 0.0f, 0.0f) (0.0f, 80.0f) 100.0f

        Expect.isGreaterThan voice.Pan 0.5f "panned right"

      testCase "source beyond max distance stays silent"
      <| fun _ ->
        let voice =
          Attenuation2D.compute (0.0f, 0.0f, 0.0f) (500.0f, 0.0f) 100.0f

        Expect.equal voice.Volume 0.0f "clamped to silence"
    ]

    testList "Fade" [
      testCase "starts at the start volume"
      <| fun _ ->
        Expect.equal (Fade.volume 0.2f 1.0f 0.0f 2.0f) 0.2f "start value"

      testCase "ends at the target volume"
      <| fun _ ->
        Expect.equal (Fade.volume 0.2f 1.0f 2.0f 2.0f) 1.0f "target value"

      testCase "past the end holds the target"
      <| fun _ ->
        Expect.equal (Fade.volume 0.2f 1.0f 5.0f 2.0f) 1.0f "holds target"

      testCase "half way is the midpoint"
      <| fun _ ->
        Expect.floatClose
          Accuracy.medium
          (float(Fade.volume 0.0f 1.0f 1.0f 2.0f))
          0.5
          "midpoint"

      testCase "zero duration jumps to the target"
      <| fun _ ->
        Expect.equal (Fade.volume 0.2f 0.7f 0.0f 0.0f) 0.7f "instant fade"
    ]

    testList "LoopChannel" [
      testCase "create starts stopped at full volume"
      <| fun _ ->
        let state = LoopChannel.create()

        Expect.equal state.Playback LoopPlaybackState.Stopped "stopped"
        Expect.equal state.TargetVolume 1.0f "slider volume"
        Expect.equal state.AppliedVolume 1.0f "applied volume"
        Expect.isFalse state.FadeActive "no fade"

      testCase "setVolume clamps and clears active fade"
      <| fun _ ->
        let mutable state = LoopChannel.create()
        LoopChannel.beginPlay &state
        LoopChannel.startFade(0.0f, 2.0f, &state) |> ignore

        let high = LoopChannel.setVolume(1.5f, &state)
        Expect.equal high 1.0f "clamped high"
        Expect.isFalse state.FadeActive "fade cleared"

        let low = LoopChannel.setVolume(-0.2f, &state)
        Expect.equal low 0.0f "clamped low"
        Expect.equal state.TargetVolume 0.0f "slider updated"
        Expect.equal state.AppliedVolume 0.0f "applied updated"

      testCase "pause and resume only transition matching states"
      <| fun _ ->
        let mutable state = LoopChannel.create()

        Expect.isFalse (LoopChannel.pause &state) "cannot pause stopped"
        Expect.isFalse (LoopChannel.resume &state) "cannot resume stopped"

        LoopChannel.beginPlay &state
        Expect.isFalse (LoopChannel.resume &state) "cannot resume playing"
        Expect.isTrue (LoopChannel.pause &state) "pauses playing"
        Expect.equal state.Playback LoopPlaybackState.Paused "paused"
        Expect.isFalse (LoopChannel.pause &state) "cannot pause twice"
        Expect.isTrue (LoopChannel.resume &state) "resumes paused"
        Expect.equal state.Playback LoopPlaybackState.Playing "playing"

      testCase "beginPlay cancels fade and starts at slider volume"
      <| fun _ ->
        let mutable state = LoopChannel.create()
        LoopChannel.setVolume(0.4f, &state) |> ignore
        LoopChannel.beginPlay &state
        LoopChannel.startFade(0.0f, 1.0f, &state) |> ignore
        LoopChannel.tick(0.5f, &state) |> ignore

        LoopChannel.beginPlay &state
        Expect.isFalse state.FadeActive "fade cancelled"
        Expect.equal state.Playback LoopPlaybackState.Playing "playing"
        Expect.equal state.AppliedVolume 0.4f "restores slider volume"

      testCase "fade to zero stops on completion and restores slider volume"
      <| fun _ ->
        let mutable state = LoopChannel.create()
        LoopChannel.setVolume(0.8f, &state) |> ignore
        LoopChannel.beginPlay &state

        let startAction = LoopChannel.startFade(0.0f, 1.0f, &state)
        Expect.equal startAction LoopFadeAction.NoChange "starts gradual fade"

        let midAction = LoopChannel.tick(0.5f, &state)

        match midAction with
        | LoopFadeAction.ApplyVolume v ->
          Expect.floatClose Accuracy.medium (float v) 0.4 "midpoint"
        | other -> failtest $"Expected ApplyVolume at midpoint, got %A{other}"

        let endAction = LoopChannel.tick(0.5f, &state)
        Expect.equal endAction LoopFadeAction.StopNow "stops at end"
        Expect.equal state.Playback LoopPlaybackState.Stopped "stopped"
        Expect.equal state.TargetVolume 0.8f "slider preserved"
        Expect.equal state.AppliedVolume 0.8f "applied reset to slider"
        Expect.isFalse state.FadeActive "fade finished"

      testCase "fade to positive volume holds target without changing slider"
      <| fun _ ->
        let mutable state = LoopChannel.create()
        LoopChannel.setVolume(0.6f, &state) |> ignore
        LoopChannel.beginPlay &state

        LoopChannel.startFade(0.2f, 1.0f, &state) |> ignore
        let endAction = LoopChannel.tick(1.5f, &state)

        Expect.equal endAction (LoopFadeAction.ApplyVolume 0.2f) "holds target"
        Expect.equal state.Playback LoopPlaybackState.Playing "still playing"
        Expect.equal state.TargetVolume 0.6f "slider unchanged"
        Expect.equal state.AppliedVolume 0.2f "applied at target"

      testCase "zero-duration fade jumps immediately"
      <| fun _ ->
        let mutable state = LoopChannel.create()
        LoopChannel.setVolume(0.5f, &state) |> ignore
        LoopChannel.beginPlay &state

        let toPos = LoopChannel.startFade(0.9f, 0.0f, &state)
        Expect.equal toPos (LoopFadeAction.ApplyVolume 0.9f) "instant set"
        Expect.equal state.TargetVolume 0.9f "slider updated"

        let toZero = LoopChannel.startFade(0.0f, 0.0f, &state)
        Expect.equal toZero LoopFadeAction.StopNow "instant stop"
        Expect.equal state.Playback LoopPlaybackState.Stopped "stopped"
        Expect.equal state.TargetVolume 0.9f "slider preserved on stop"
    ]
  ]
