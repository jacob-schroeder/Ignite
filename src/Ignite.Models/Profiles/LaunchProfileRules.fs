namespace Ignite.Models.Profiles

open System

type LaunchProfileRules =
    static member MaxContextSize = 1_048_576

    static member Validate(name: string, existingNames: string[], contextSize: int, useDraft: bool, draftPath: string) =
        if String.IsNullOrWhiteSpace(name) then "Enter a configuration name."
        elif existingNames |> Array.exists (fun n -> String.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase)) then
            "This model already has a configuration with that name."
        elif contextSize < 0 then "Context size must be zero (engine default) or a positive number."
        elif contextSize > LaunchProfileRules.MaxContextSize then "Splash accepts at most 1,048,576 context tokens."
        elif useDraft && String.IsNullOrWhiteSpace(draftPath) then "No compatible local draft was discovered."
        else ""
