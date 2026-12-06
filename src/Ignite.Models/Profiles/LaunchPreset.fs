namespace Ignite.Models.Profiles

type LaunchPreset =
    { Key: string
      Name: string
      Engine: string
      UseDraft: bool
      UseModelDirectory: bool
      TuningArguments: string[]
      SortOrder: int }

    static member DecodeModelId = "unsloth/Qwen4-35B-A3B-GGUF:UD-Q6_K"
