namespace Ignite.Models.Discovery.Formats

open System
open System.IO
open System.Text.Json
open Ignite.Models.Discovery.Storage

module internal SafeTensorHeaderReader =
    open ModelFiles
    open ModelMetadataJson

    /// Header offsets give the complete size without reading the tensor payload.
    let isComplete path =
        tryRead (fun () ->
            use stream = File.OpenRead(path)
            use reader = new BinaryReader(stream)
            let length = reader.ReadUInt64()
            if length = 0UL || length > 100_000_000UL || length > uint64 (stream.Length - 8L) then false else
            use doc = JsonDocument.Parse(ReadOnlyMemory(reader.ReadBytes(int length)))
            let tensors = objectProperties doc.RootElement |> Array.filter (fun p -> p.Name <> "__metadata__")
            let payload = stream.Length - stream.Position
            let ends =
                tensors |> Array.choose (fun p ->
                    tryGetProperty "data_offsets" p.Value |> Option.bind (fun a ->
                        if a.ValueKind = JsonValueKind.Array && a.GetArrayLength() = 2 then
                            match a[0].TryGetInt64(), a[1].TryGetInt64() with
                            | (true, first), (true, last) when first >= 0L && last >= first && last <= payload -> Some last
                            | _ -> None
                        else None))
            ends.Length = tensors.Length && ends.Length > 0 && Array.max ends = payload)
        |> Option.defaultValue false
