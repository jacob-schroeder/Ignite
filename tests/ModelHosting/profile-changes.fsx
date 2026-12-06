#load "../../src/Ignite.Models/Profiles/ModelBuild.fs"
#load "../../src/Ignite.Models/Profiles/LaunchPreset.fs"
#load "../../src/Ignite.Models/Profiles/LaunchProfile.fs"

open Ignite.Models.Profiles

let build =
    { Id = "build"; Name = "MLX"; Family = "fixture"; ModelId = "local/fixture"
      ModelPath = "weights"; Format = "MLX"; DraftPath = "draft"; Prepared = true }

let preset =
    { Key = "stock"; Name = "Original"; Engine = "Splash"; UseDraft = false
      UseModelDirectory = false; TuningArguments = [| "--verify-rows"; "auto" |]; SortOrder = 1 }

let running = LaunchProfile.FromPreset(build, preset, preset.Name, "")
let check expected candidate =
    if running.MatchesLaunch(candidate) <> expected then
        failwithf "Incorrect launch comparison for %A" candidate

check true { running with Name = "Renamed"; Benchmark = "updated result"; SortOrder = 2
                          TuningArguments = Array.copy running.TuningArguments }
check false { running with TuningArguments = [| "--verify-rows"; "all" |] }
check false { running with ContextSize = 8192 }
check false { running with PersistentCache = true }
check false { running with UseDraft = true }
check false { running with UseModelDirectory = true }
check false { running with Engine = "Prefill" }
check false { running with Id = "different-configuration" }

let withDraft = { running with UseDraft = true }
if withDraft.MatchesLaunch({ withDraft with DraftPath = "another-draft" }) then
    failwith "Changing the explicit draft must require a restart."
if withDraft.MatchesLaunch({ withDraft with ModelPath = "another-build" }) then
    failwith "Changing the model directory must require a restart."

printfn "Passed checks for launch-setting changes and display-only edits."
