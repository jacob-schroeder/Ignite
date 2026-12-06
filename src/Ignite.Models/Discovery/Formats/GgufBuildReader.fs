namespace Ignite.Models.Discovery.Formats

open System
open System.IO
open System.Text.RegularExpressions
open Ignite.Models.Profiles
open Ignite.Models.Discovery.Storage
open Ignite.Models.Discovery

module internal GgufBuildReader =
    open ModelFiles
    open ModelBuildIdentity

    let tryReadBuild dir (paths: string[]) =
        if not (WeightShards.isComplete paths) || not (paths |> Array.forall hasContent) then None else
        let path = paths[0]
        let stem = WeightShards.baseName path
        let q = quantizationSuffix.Match(stem)
        let source = huggingFaceRepositoryId dir
        let fallback = if q.Success then stem.Substring(0,q.Index) else stem
        if isAuxiliaryModel stem || isAuxiliaryModel source then None else
        tryRead (fun () ->
            let first = GgufHeaderReader.inspect path
            for i in 1..paths.Length-1 do GgufHeaderReader.inspect paths[i] |> ignore
            first) |> Option.bind (fun meta ->
            let value key = match meta.TryGetValue(key) with true, s -> s | _ -> ""
            let architecture = value "general.architecture"
            if isAuxiliaryModel (value "general.name") || isAuxiliaryModel architecture || architecture.Contains("bert", StringComparison.OrdinalIgnoreCase)
               || [ "adapter";"projector";"vocab" ] |> List.contains (value "general.type") then None else
            let family =
                if source <> "" then normalizeFamilyName (source.Split('/')[1])
                else
                    let meaningful label =
                        not (String.IsNullOrWhiteSpace(label)) && not (Regex.IsMatch(label,@"(?i)^(?:ggml[-_. ]*)?(?:model|weights|checkpoint|gguf)$"))
                    [fallback;value "general.name";value "general.basename"]
                    |> List.tryFind meaningful |> Option.defaultValue (DirectoryInfo(dir).Name) |> normalizeFamilyName
            let variant = if q.Success then q.Groups["q"].Value.ToUpperInvariant() + " GGUF" else "GGUF"
            let anchor = weightKey paths
            Some(anchor,{ Id=buildId anchor; Family=family; Name=variant; ModelId=localModelId family dir
                          ModelPath=path; Format="GGUF"; DraftPath=""; Prepared=false }))
