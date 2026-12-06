namespace Ignite.Models.Profiles

/// Installed model weights and the local paths the engine needs to load them.
[<CLIMutable>]
type ModelBuild =
    { Id: string
      Family: string
      Name: string
      ModelId: string
      ModelPath: string
      Format: string
      DraftPath: string
      Prepared: bool }
