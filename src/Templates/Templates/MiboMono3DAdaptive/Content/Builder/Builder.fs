module MiboMono3DAdaptive.Content.Builder

open Microsoft.Xna.Framework
open Microsoft.Xna.Framework.Content.Pipeline
open Microsoft.Xna.Framework.Content.Pipeline.Audio
open Microsoft.Xna.Framework.Content.Pipeline.Processors
open MonoGame.Framework.Content.Pipeline.Builder

type Builder() =
  inherit ContentBuilder()

  override _.GetContentCollection() =
    let content = ContentCollection()

    // Add one Include line per asset, with the source path relative to
    // the Content folder and the asset name without a file extension, e.g.
    // content.Include("player.png", "player", TextureImporter(), TextureProcessor())

    content :> IContentCollection
