namespace Ignite.Models.Discovery.Storage

open System
open System.IO

module internal ModelStoreLocations =
    open ModelFiles
    open ModelMetadataJson

    let private home () = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
    let private env name fallback =
        match Environment.GetEnvironmentVariable(name) with
        | null | "" -> fallback
        | path -> path

    let private expand (p: string) = if p.StartsWith("~/") then Path.Combine(home(), p.Substring(2)) else p
    let private huggingFaceHub () =
        env "HF_HUB_CACHE" (env "HUGGINGFACE_HUB_CACHE" (Path.Combine(env "HF_HOME" (Path.Combine(env "XDG_CACHE_HOME" (Path.Combine(home(),".cache")), "huggingface")), "hub"))) |> expand
    let splashManifestDirectory () =
        let appData =
            if OperatingSystem.IsMacOS() then Path.Combine(home(),"Library","Application Support")
            else Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        Path.Combine(expand (env "SPLASH_DATA_DIR" (Path.Combine(appData,"Splash"))), "models", ".resolved")

    let private lmStudioHome () =
        tryRead (fun () -> File.ReadAllText(Path.Combine(home(), ".lmstudio-home-pointer")).Trim())
        |> Option.filter Path.IsPathFullyQualified |> Option.defaultWith (fun () -> Path.Combine(home(),".lmstudio"))

    let resolveRoots extras =
        let lm = lmStudioHome ()
        let library =
            readJson (Path.Combine(lm,"settings.json")) |> Option.map (stringProperty "downloadsFolder")
            |> Option.filter Path.IsPathFullyQualified |> Option.defaultValue (Path.Combine(lm,"models"))
        Array.append [| splashManifestDirectory (); huggingFaceHub (); library |] (if isNull extras then [||] else extras)
        |> Array.choose (fun p ->
            if String.IsNullOrWhiteSpace(p) then None else tryRead (fun () -> Path.GetFullPath(expand p)))
        |> Array.distinct
