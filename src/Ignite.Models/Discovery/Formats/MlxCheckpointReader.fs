namespace Ignite.Models.Discovery.Formats

open System
open System.IO
open System.Text.Json
open System.Text.RegularExpressions
open Ignite.Models.Profiles
open Ignite.Models.Discovery.Storage
open Ignite.Models.Discovery

module internal MlxCheckpointReader =
    open ModelFiles
    open ModelMetadataJson
    open ModelBuildIdentity

    type Checkpoint =
        | TargetBuild of weightKey: string * ModelBuild
        | DraftFor of family: string * directory: string

    let findWeightFiles dir =
        let index = Path.Combine(dir, "model.safetensors.index.json")
        if File.Exists(index) then
            readJson index |> Option.bind (tryGetProperty "weight_map") |> Option.map objectProperties
            |> Option.bind (fun map ->
                let names = map |> Array.map (fun p -> string p.Value) |> Array.distinct |> Array.sort
                if names.Length > 0 && names |> Array.forall (fun name ->
                    Path.GetFileName(name) = name && name.EndsWith(".safetensors",StringComparison.Ordinal)) then
                    Some (names |> Array.map (fun name -> Path.Combine(dir, name)))
                else None)
        else
            let single = Path.Combine(dir,"model.safetensors")
            if File.Exists(single) then Some [|single|] else None

    let private hasTokenizer dir =
        [dir;Path.Combine(dir,"tokenizer-compat")]
        |> List.exists (fun root -> hasContent (Path.Combine(root,"tokenizer.json")) && hasContent (Path.Combine(root,"tokenizer_config.json")))

    let private classify dir weights (config: JsonElement) =
        let architectures =
            tryGetProperty "architectures" config |> Option.filter (fun a -> a.ValueKind = JsonValueKind.Array)
            |> Option.map (fun a -> a.EnumerateArray() |> Seq.map string |> String.concat " ") |> Option.defaultValue ""
        let source = huggingFaceRepositoryId dir
        let label = if source <> "" then source.Split('/')[1] else DirectoryInfo(dir).Name
        let q = tryGetProperty "quantization" config
        if architectures.Contains("DFlash2DraftModel", StringComparison.OrdinalIgnoreCase) then
            // A usable DFlash2 requires complete weights and an identifiable target.
            // The CLI accepts this snapshot path; ordinary speculative models are not interchangeable.
            let target =
                ["base_model_name_or_path";"target_model_name_or_path";"target_model"]
                |> List.tryPick (fun key ->
                    let value = stringProperty key config
                    if value <> "" then Some (normalizeFamilyName (Path.GetFileName(value))) else None)
                |> Option.defaultWith (fun () ->
                    let m = Regex.Match(label,@"(?i)^(.+)[-_.]dflash2(?:[-_.]draft)?$")
                    if m.Success then normalizeFamilyName m.Groups[1].Value else "")
            if target <> "" && weights |> Array.forall SafeTensorHeaderReader.isComplete then Some (DraftFor(target, dir)) else None
        elif isAuxiliaryModel label || Regex.IsMatch(architectures, "(?i)draft|embedding|classification|bert|rerank|encoderonly")
             || (q.IsNone && not (source.StartsWith("mlx-community/") || label.Contains("mlx",StringComparison.OrdinalIgnoreCase))) then None
        elif hasTokenizer dir && (weights |> Array.forall SafeTensorHeaderReader.isComplete) then
            let bits = q |> Option.bind (tryGetProperty "bits")
            let variant = bits |> Option.map (fun b -> "MLX " + string b + "-bit") |> Option.defaultValue "MLX"
            let original = stringProperty "_name_or_path" config
            let family =
                if source = "" && original.Contains("/") && not (Path.IsPathFullyQualified(original)) then normalizeFamilyName (Path.GetFileName(original))
                else normalizeFamilyName label
            let anchor = weightKey weights
            let build =
                { Id = buildId anchor
                  Family = family
                  Name = variant
                  ModelId = localModelId family dir
                  ModelPath = dir
                  Format = "MLX"
                  DraftPath = ""
                  Prepared = false }
            Some (TargetBuild(anchor, build))
        else None

    let tryReadCheckpoint dir weights =
        readJson (Path.Combine(dir, "config.json")) |> Option.bind (classify dir weights)
