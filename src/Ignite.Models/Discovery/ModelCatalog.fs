namespace Ignite.Models.Discovery

open System
open System.Collections.Generic
open System.IO
open Ignite.Models.Profiles
open Ignite.Models.Discovery.Storage
open Ignite.Models.Discovery.Formats
open Ignite.Models.Discovery.Storage.ModelFiles
open Ignite.Models.Discovery.ModelBuildIdentity

[<AbstractClass; Sealed>]
type ModelCatalog private () =
    static member Roots(extraRoots: string[]) = ModelStoreLocations.resolveRoots extraRoots

    static member Discover(extraRoots: string[]) =
        let builds = Dictionary<string,ModelBuild>(pathComparer)
        let drafts = Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
        let addBuild (key, build) = builds.TryAdd(key, build) |> ignore
        let storeRoots = ModelStoreLocations.resolveRoots extraRoots
        for dir in subdirectories (ModelStoreLocations.splashManifestDirectory ()) do
            tryRead (fun () -> SplashManifestReader.tryReadBuild dir) |> Option.flatten |> Option.iter addBuild

        let visited = HashSet<string>(pathComparer)
        let rec scan dir =
            let realDir = canonicalPath dir
            if visited.Add(realDir) && Directory.Exists(dir) then
                let children = entries dir
                let ggufFiles = children |> Array.filter (fun p -> p.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
                for _, files in ggufFiles |> Array.groupBy WeightShards.baseName do
                    if not (builds.ContainsKey(weightKey files)) then
                        GgufBuildReader.tryReadBuild dir files |> Option.iter addBuild
                if children |> Array.exists (fun p -> Path.GetFileName(p) = "config.json") then
                    match MlxCheckpointReader.findWeightFiles dir with
                    | Some weights when not (builds.ContainsKey(weightKey weights)) ->
                        match MlxCheckpointReader.tryReadCheckpoint dir weights with
                        | Some (MlxCheckpointReader.TargetBuild(key, build)) -> addBuild (key, build)
                        | Some (MlxCheckpointReader.DraftFor(family, path)) -> drafts.TryAdd(family, path) |> ignore
                        | None -> ()
                    | _ -> ()
                for child in children do
                    let name = Path.GetFileName(child)
                    if not (name.StartsWith(".")) && not (List.contains name ["blobs";"refs"]) && Directory.Exists(child) then
                        tryRead (fun () -> scan child) |> ignore
        for root in storeRoots do
            if not (pathComparer.Equals(root, ModelStoreLocations.splashManifestDirectory ())) then tryRead (fun () -> scan root) |> ignore
        builds.Values |> Seq.map (fun build ->
            match drafts.TryGetValue(build.Family) with
            | true, dir when build.DraftPath = "" -> { build with DraftPath = dir }
            | _ -> build)
        |> Seq.sortBy (fun b -> b.Family, (if b.Prepared then 0 else 1), b.Name, b.Id) |> Seq.toArray
