namespace Ignite.Models.Discovery.Storage

open System.IO
open System.Text.Json

module internal ModelMetadataJson =
    open ModelFiles

    let readJson path =
        tryRead (fun () ->
            use stream = File.OpenRead(path)
            use doc = JsonDocument.Parse(stream)
            doc.RootElement.Clone())

    let tryGetProperty (name: string) (j: JsonElement) =
        if j.ValueKind = JsonValueKind.Object then
            match j.TryGetProperty(name) with true, value -> Some value | _ -> None
        else None

    let stringProperty name j =
        tryGetProperty name j |> Option.filter (fun v -> v.ValueKind = JsonValueKind.String)
        |> Option.map _.GetString() |> Option.defaultValue ""

    let objectProperties (j: JsonElement) =
        if j.ValueKind = JsonValueKind.Object then j.EnumerateObject() |> Seq.toArray else [||]
