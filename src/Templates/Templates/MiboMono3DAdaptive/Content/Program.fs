module MiboMono3DAdaptive.Content.Program

open MiboMono3DAdaptive.Content.Builder

[<EntryPoint>]
let main argv =
  // This project is shared by every MiboMono3DAdaptive client, so there is no
  // meaningful default platform. BuildContent.targets always passes
  // "build -p $(MonoGamePlatform) ..."; direct runs must do the same.
  if argv.Length = 0 then
    eprintfn "MiboMono3DAdaptive.Content builds one platform per invocation."
    eprintfn "Pass builder arguments such as:"
    eprintfn "  build -p <platform> -s <assets> -o <output> -i <intermediate>"

    -1
  else
    let builder = Builder()
    builder.Run argv |> ignore

    if builder.FailedToBuild > 0u then -1 else 0
