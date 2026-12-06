namespace Ignite.Models.Discovery.Formats

open System.IO
open System.Text.RegularExpressions

module internal WeightShards =
    let private shard = Regex(@"^(?<name>.+)-(?<part>\d{5})-of-(?<total>\d{5})$", RegexOptions.IgnoreCase)

    let baseName path =
        shard.Replace(Path.GetFileNameWithoutExtension(path: string), "${name}")

    let isComplete (paths: string[]) =
        if paths.Length = 0 then false else
        let parts = paths |> Array.map (fun p -> shard.Match(Path.GetFileNameWithoutExtension(p)))
        if parts |> Array.forall (fun m -> not m.Success) then paths.Length = 1 else
        parts |> Array.forall _.Success &&
        let total = int parts[0].Groups["total"].Value
        let numbers = parts |> Array.map (fun m -> int m.Groups["part"].Value) |> Set.ofArray
        total = paths.Length && (parts |> Array.forall (fun m -> int m.Groups["total"].Value = total)) && numbers = Set.ofList [1..total]
