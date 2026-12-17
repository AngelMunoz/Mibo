module Proof.Program

[<EntryPoint>]
let main _ =
    Proof.OptionResult.run ()
    Proof.FsToolkit.run ()
    Proof.ActivePatterns.run ()
    printfn "All combinator, FsToolkit.ErrorHandling, and active-pattern proofs passed."
    0
