namespace Ignite.Models.Discovery

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.RegularExpressions
open Ignite.Models.Discovery.Storage

module internal ModelBuildIdentity =
    open ModelFiles

    let quantizationSuffix = Regex(@"(?i)(?:^|[._-])(?<q>(?:UD-|AD-)?(?:I?Q\d(?:[_-][A-Z0-9]+)*|[BF]+16|F32))$")
    let isAuxiliaryModel (s: string) = Regex.IsMatch(s, @"(?i)(?:^|[/_. -])(?:mmproj|mtp|projector|lora|adapter|embedding[s]?|embed|rerank(?:er)?|dflash\d*|draft)(?:$|[/_. -])")
    let normalizeFamilyName (s: string) =
        Regex.Replace(s,@"(?i)(?:[-_. ]+(?:GGUF|MLX|\d+[-_]?bit(?:[-_]text)?))+$","").Trim()
    let huggingFaceRepositoryId (path: string) =
        let mutable dir = DirectoryInfo(path)
        let mutable found = ""
        while dir <> null && found = "" do
            if dir.Name.StartsWith("models--",StringComparison.Ordinal) then
                let parts = dir.Name.Substring(8).Split("--",2,StringSplitOptions.None)
                if parts.Length = 2 then found <- parts[0] + "/" + parts[1]
            dir <- dir.Parent
        found

    // HF revisions can share the first shard while replacing a later one.
    let weightKey (files: string[]) =
        files |> Array.map canonicalPath |> Array.sortWith (fun a b -> pathComparer.Compare(a,b))
        |> String.concat "\u0000"

    let buildId (anchor: string) =
        let value = if OperatingSystem.IsWindows() then anchor.ToUpperInvariant() else anchor
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))

    let localModelId family (path: string) =
        let source = huggingFaceRepositoryId path
        if source <> "" then source else "local/" + Regex.Replace(family,@"[^\w.\-]+","-")
