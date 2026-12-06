namespace Ignite.Models.Profiles

/// A launchable configuration, resolved against the current model library.
type LaunchProfile =
    { Id: string
      Name: string
      BuildId: string
      BuildName: string
      Family: string
      ModelId: string
      ModelPath: string
      Format: string
      DraftPath: string
      Engine: string
      Prepared: bool
      UseDraft: bool
      UseModelDirectory: bool
      TuningArguments: string[]
      SortOrder: int
      PersistentCache: bool
      ContextSize: int
      Benchmark: string }

    member profile.DraftMode =
        if profile.UseDraft then "Local DFlash2" else "Automatic (Splash)"

    member profile.EngineDisplayName =
        match profile.Engine with
        | "Prefill" -> "Splash · Prefill prototype"
        | "Decode" -> "Splash · Q6 copy verification"
        | "Combined" -> "Splash · Q6 prefill and copy verification"
        | engine -> engine

    member profile.LoadsFromModelDirectory =
        not profile.Prepared || profile.UseModelDirectory || (profile.Format = "MLX" && profile.UseDraft)

    /// Two selections match if the same profile would launch the same model with the same settings.
    member profile.MatchesLaunch(other: LaunchProfile) =
        profile.Id = other.Id && profile.BuildId = other.BuildId && profile.ModelId = other.ModelId &&
        profile.Engine = other.Engine && profile.LoadsFromModelDirectory = other.LoadsFromModelDirectory &&
        (not profile.LoadsFromModelDirectory || profile.ModelPath = other.ModelPath) &&
        profile.UseDraft = other.UseDraft && (not profile.UseDraft || profile.DraftPath = other.DraftPath) &&
        profile.ContextSize = other.ContextSize && profile.PersistentCache = other.PersistentCache &&
        profile.TuningArguments = other.TuningArguments

    static member FromPreset(build: ModelBuild, preset: LaunchPreset, name: string, benchmark: string) =
        { Id = build.Id + "/" + preset.Key
          Name = name
          BuildId = build.Id
          BuildName = build.Name
          Family = build.Family
          ModelId = build.ModelId
          ModelPath = build.ModelPath
          Format = build.Format
          DraftPath = build.DraftPath
          Engine = preset.Engine
          Prepared = build.Prepared
          UseDraft = preset.UseDraft
          UseModelDirectory = preset.UseModelDirectory
          TuningArguments = preset.TuningArguments
          SortOrder = preset.SortOrder
          PersistentCache = false
          ContextSize = 0
          Benchmark = benchmark }

    member profile.WithCustomSettings(id, name, contextSize, useDraft, persistentCache) =
        { profile with Id = id; Name = name; ContextSize = contextSize
                       UseDraft = useDraft; PersistentCache = persistentCache; SortOrder = System.Int32.MaxValue; Benchmark = "" }

    member profile.WithBenchmark(summary: string) = { profile with Benchmark = summary }
