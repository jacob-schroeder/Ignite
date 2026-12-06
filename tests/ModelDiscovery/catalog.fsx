#load "../../src/Ignite.Models/Profiles/ModelBuild.fs"
#load "../../src/Ignite.Models/Discovery/Storage/ModelFiles.fs"
#load "../../src/Ignite.Models/Discovery/Storage/ModelMetadataJson.fs"
#load "../../src/Ignite.Models/Discovery/Storage/ModelStoreLocations.fs"
#load "../../src/Ignite.Models/Discovery/ModelBuildIdentity.fs"
#load "../../src/Ignite.Models/Discovery/Formats/WeightShards.fs"
#load "../../src/Ignite.Models/Discovery/Formats/GgufHeaderReader.fs"
#load "../../src/Ignite.Models/Discovery/Formats/GgufBuildReader.fs"
#load "../../src/Ignite.Models/Discovery/Formats/SafeTensorHeaderReader.fs"
#load "../../src/Ignite.Models/Discovery/Formats/MlxCheckpointReader.fs"
#load "../../src/Ignite.Models/Discovery/Storage/SplashManifestReader.fs"
#load "../../src/Ignite.Models/Discovery/ModelCatalog.fs"


open System
open System.IO
open System.Text
open System.Text.Json
open Ignite.Models.Discovery

// Run with dotnet fsi tests/ModelDiscovery/catalog.fsx. Fixtures have valid headers and four tiny weights.
let root = Directory.CreateTempSubdirectory("ignite-catalog-").FullName
let family = "Fixture-" + Guid.NewGuid().ToString("N")
let path dir name = Path.Combine(dir, name)
let folder dir = Directory.CreateDirectory(dir).FullName
let json (file: string) (value: obj) = File.WriteAllText(file, JsonSerializer.Serialize(value))
let ggufNamed file architecture name truncate =
    use data = new MemoryStream()
    use writer = new BinaryWriter(data)
    let text (value:string) =
        let bytes = Encoding.UTF8.GetBytes(value)
        writer.Write(uint64 bytes.Length)
        writer.Write(bytes)
    writer.Write(0x46554747u)
    writer.Write(3u)
    writer.Write(1UL)
    writer.Write(if name = "" then 1UL else 2UL)
    if name <> "" then
        text "general.name"
        writer.Write(8u)
        text name
    text "general.architecture"
    writer.Write(8u)
    text architecture
    text "test.weight"
    writer.Write(1u)  // vector of four FP32 elements at offset zero
    writer.Write(4UL)
    writer.Write(0u)
    writer.Write(0UL)
    while data.Position % 32L <> 0L do writer.Write(0uy)
    writer.Write(Array.zeroCreate<byte> (if truncate then 2 else 16))
    File.WriteAllBytes(file, data.ToArray())

let gguf file architecture truncate = ggufNamed file architecture "" truncate

let safeTensor file truncate =
    let header = Encoding.UTF8.GetBytes("""{"test.weight":{"dtype":"F32","shape":[4],"data_offsets":[0,16]}}""")
    use stream = File.Create(file)
    use writer = new BinaryWriter(stream)
    writer.Write(uint64 header.Length)
    writer.Write(header)
    writer.Write(Array.zeroCreate<byte> (if truncate then 2 else 16))

let mlx parent name truncate =
    let dir = folder (path parent name)
    json (path dir "config.json") {| quantization = {| bits = 4 |}; architectures = [|"TestForCausalLM"|] |}
    for fn in ["tokenizer.json"; "tokenizer_config.json"] do json (path dir fn) {| |}
    let a, b = "model-00001-of-00002.safetensors","model-00002-of-00002.safetensors"
    safeTensor (path dir a) false
    safeTensor (path dir b) truncate
    json (path dir "model.safetensors.index.json") {| weight_map = Map ["tensor1",a;"tensor2",b] |}
    dir

let hub = folder (path root "hub")
let splash = folder (path root "splash")
let custom = folder (path root "weights")
let envNames = [ "SPLASH_DATA_DIR", splash; "HF_HUB_CACHE", hub ]
let saved = envNames |> List.map (fun (k,_) -> k, Environment.GetEnvironmentVariable(k))
let require condition message = if not condition then failwith message
try
    for key, value in envNames do Environment.SetEnvironmentVariable(key,value)

    let repo = folder (Path.Combine(hub, "models--mlx-community--" + family + "-4bit", "snapshots"))
    let snapshot = mlx repo "abcdef" false
    let dir = folder (path custom "files")
    let target = path dir (family + "-Q4_K_M.gguf")
    gguf target "llama" false
    gguf (path dir (family + "-incomplete-Q4_K_M.gguf")) "llama" true
    gguf (path dir (family + "-missing-Q4_K_M-00001-of-00002.gguf")) "llama" false
    gguf (path dir (family + "-partial-Q4_K_M-00001-of-00002.gguf")) "llama" false
    gguf (path dir (family + "-partial-Q4_K_M-00002-of-00002.gguf")) "llama" true
    gguf (path dir (family + "-aux-Q4_K_M.gguf")) "bert" false
    gguf (path dir (family + "-mmproj-Q4_K_M.gguf")) "llama" false
    let incomplete = mlx custom (family + "-broken-4bit") true
    let missingTokenizer = mlx custom (family + "-no-tokenizer-4bit") false
    File.Delete(path missingTokenizer "tokenizer.json")
    let draft = folder (path custom (family + "-DFlash2"))
    json (path draft "config.json") {| architectures = [|"DFlash2DraftModel"|] |}
    safeTensor (path draft "model.safetensors") false

    let testLinks =
        try
            let alias = folder (path custom "alias")
            File.CreateSymbolicLink(path alias (Path.GetFileName(target)),target) |> ignore
            Directory.CreateSymbolicLink(path alias "loop",alias) |> ignore
            true
        with :? UnauthorizedAccessException | :? PlatformNotSupportedException -> false

    let scan () = ModelCatalog.Discover [|custom|] |> Array.filter (fun b -> b.Family.StartsWith(family,StringComparison.Ordinal))
    let builds = scan ()
    require (builds.Length = 2 && builds |> Array.forall (fun b -> b.Family = family)) "Expected one family and two complete builds"
    require (builds |> Array.forall (fun b -> b.DraftPath = draft)) "Compatible draft should attach to each build"
    require (builds |> Array.exists (fun b -> b.ModelPath = snapshot && b.ModelId = "mlx-community/" + family + "-4bit")) "Missing Hugging Face build identity"
    let ids = builds |> Array.map _.Id |> Set.ofArray
    require (ids.Count = 2 && (scan () |> Array.map _.Id |> Set.ofArray) = ids) "Build identities must be distinct and stable"
    let resolved = folder (Path.Combine(splash, "models", ".resolved", "fixture"))
    let modelId = "fixture/" + family + "-GGUF:Q4_K_M"
    let files = Map [ "target/" + Path.GetFileName(target), {| path = target; bytes = FileInfo(target).Length |}
                      "draft/config.json", {| path = path draft "config.json"; bytes = FileInfo(path draft "config.json").Length |}
                      "draft/model.safetensors", {| path = path draft "model.safetensors"; bytes = FileInfo(path draft "model.safetensors").Length |} ]
    json (path resolved "model.json") {| family = family; model = modelId; target_format = "gguf"; files = files |}
    // A named Splash alias may include a colon, which Windows disallows in a directory name.
    if testLinks && not (OperatingSystem.IsWindows()) then
        folder (Path.Combine(splash,"models","fixture")) |> ignore
        Directory.CreateSymbolicLink(Path.Combine(splash,"models",modelId),resolved) |> ignore
        let again = scan ()
        require (again.Length = 2 && again |> Array.exists (fun b -> b.Prepared && b.ModelId = modelId)) "Registered Splash alias should enrich, not duplicate, its build"

    safeTensor (path incomplete "model-00002-of-00002.safetensors") false
    require ((scan ()).Length = 3) "Completing the final shard should make the new build discoverable"
    for suffix in ["-first";"-second"] do
        let anonymous = folder (path custom suffix)
        ggufNamed (path anonymous "model.gguf") "llama" (family + suffix) false
    let fallbackFamily = family + "-from-directory"
    gguf (path (folder (path custom fallbackFamily)) "model.gguf") "llama" false
    let families = scan () |> Array.map _.Family |> Set.ofArray
    require (families.Contains(family+"-first") && families.Contains(family+"-second") && families.Contains(fallbackFamily)) "Generic GGUF filenames need distinct metadata or directory identities"

    printfn "Passed catalog checks for two formats, shards, truncation, draft association, auxiliary weights, aliases and stable identities."
finally
    for key, value in saved do Environment.SetEnvironmentVariable(key,value)
    Directory.Delete(root,true)
