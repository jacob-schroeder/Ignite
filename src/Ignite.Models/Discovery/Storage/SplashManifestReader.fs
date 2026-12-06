namespace Ignite.Models.Discovery.Storage

open System
open System.IO
open System.Text.Json
open Ignite.Models.Profiles
open Ignite.Models.Discovery
open Ignite.Models.Discovery.Formats

module internal SplashManifestReader =
    open ModelFiles
    open ModelBuildIdentity
    open ModelMetadataJson

    let tryReadBuild dir =
        readJson (Path.Combine(dir, "model.json")) |> Option.bind (fun j ->
            let family, named, fmt = stringProperty "family" j, stringProperty "model" j, stringProperty "target_format" j
            let files = tryGetProperty "files" j |> Option.map objectProperties |> Option.defaultValue [||]
            let valid (f: JsonProperty) =
                let path = stringProperty "path" f.Value
                match tryGetProperty "bytes" f.Value with
                | Some bytes when bytes.ValueKind = JsonValueKind.Number ->
                    match bytes.TryGetInt64() with
                    | true, size -> size > 0L && fileSize path = size
                    | _ -> false
                | _ -> false
            let targets =
                files |> Array.filter (fun p -> p.Name.StartsWith("target/") && (p.Name.EndsWith(".gguf") || p.Name.EndsWith(".safetensors")))
                |> Array.sortBy _.Name |> Array.map (fun p -> stringProperty "path" p.Value)
            if family = "" || isAuxiliaryModel family || targets.Length = 0 || not (files |> Array.forall valid)
               || not (WeightShards.isComplete targets) || not (List.contains fmt ["mlx-affine";"gguf"]) then None else
            let first = targets[0]
            let isGguf = fmt = "gguf"
            let folder = Path.GetDirectoryName(first)
            let modelPath = if isGguf then first else folder
            let inferred = localModelId family folder
            let modelId = if named <> "" && not (Path.IsPathRooted(named)) then named else inferred
            let modelsRoot = Path.GetDirectoryName(Path.GetDirectoryName(dir))
            let alias = Path.Combine(modelsRoot, named)
            let prepared = named <> "" && not (Path.IsPathRooted(named)) && Directory.Exists(alias) && pathComparer.Equals(canonicalPath alias,canonicalPath dir)
            let draft = files |> Array.tryFind (fun p -> p.Name = "draft/config.json") |> Option.map (fun p -> Path.GetDirectoryName(stringProperty "path" p.Value)) |> Option.defaultValue ""
            let variant =
                if isGguf then
                    let q = modelId.Split(':') |> Array.tryItem 1 |> Option.defaultValue (DirectoryInfo(folder).Name)
                    q + " GGUF"
                else
                    let bits = readJson (Path.Combine(folder,"config.json")) |> Option.bind (tryGetProperty "quantization") |> Option.bind (tryGetProperty "bits")
                    match bits with Some b -> "MLX " + string b + "-bit" | None -> "MLX"
            let anchor = weightKey targets
            Some(anchor,{ Id=buildId anchor; Family=family; Name=variant; ModelId=modelId; ModelPath=modelPath
                          Format=(if isGguf then "GGUF" else "MLX"); DraftPath=draft; Prepared=prepared }))
