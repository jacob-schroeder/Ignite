namespace Ignite.Models.Discovery.Formats

open System
open System.Collections.Generic
open System.IO
open System.Text

module internal GgufHeaderReader =
    let private invalid () = raise (InvalidDataException("Incomplete or unsupported GGUF data"))

    // (weights per block, bytes per block) in ggml's on-disk tensor type order.
    // https://github.com/ggml-org/llama.cpp/blob/master/gguf-py/gguf/constants.py
    let private layouts =
        [| 1,4; 1,2; 32,18; 32,20; 0,0; 0,0; 32,22; 32,24; 32,34; 32,36
           256,84; 256,110; 256,144; 256,176; 256,210; 256,292; 256,66; 256,74; 256,98; 256,50
           32,18; 256,110; 256,82; 256,136; 1,1; 1,2; 1,4; 1,8; 1,8; 256,56; 1,2
           0,0; 0,0; 0,0; 256,54; 256,66; 0,0; 0,0; 0,0; 32,17; 64,36; 128,18; 64,18; 1,1 |]

    /// Read only the header. Tensor offsets, shapes and encodings identify a truncated download.
    let inspect path =
        use file = File.OpenRead(path)
        use stream = new BufferedStream(file, 64 * 1024)
        use reader = new BinaryReader(stream)
        let total = uint64 file.Length
        let headerLimit = min total (128UL * 1024UL * 1024UL)
        let skip size =
            if size > headerLimit || uint64 stream.Position > headerLimit - size then invalid ()
            stream.Seek(int64 size, SeekOrigin.Current) |> ignore
        let readString () =
            let length = reader.ReadUInt64()
            if length > 1_048_576UL then invalid ()
            let data = reader.ReadBytes(int length)
            if uint64 data.Length <> length then invalid ()
            Encoding.UTF8.GetString(data)
        let scalarBytes = function
            | 0u | 1u | 7u -> 1UL | 2u | 3u -> 2UL | 4u | 5u | 6u -> 4UL
            | 10u | 11u | 12u -> 8UL | _ -> invalid ()

        if reader.ReadUInt32() <> 0x46554747u then invalid ()
        let version = reader.ReadUInt32()
        let tensors, keys = reader.ReadUInt64(), reader.ReadUInt64()
        if (version <> 2u && version <> 3u) || tensors = 0UL || tensors > 1_000_000UL || keys > 100_000UL then invalid ()
        let properties = Dictionary<string,string>()
        let mutable alignment = 32UL
        for _ in 1..int keys do
            let key = readString ()
            match reader.ReadUInt32() with
            | 8u when key.StartsWith("general.",StringComparison.Ordinal) -> properties[key] <- readString ()
            | 8u -> skip (reader.ReadUInt64())
            | 4u when key = "general.alignment" -> alignment <- uint64 (reader.ReadUInt32())
            | 9u ->
                let element = reader.ReadUInt32()
                let count = reader.ReadUInt64()
                if count > 4_000_000UL then invalid ()
                if element = 8u then
                    for _ in 1..int count do skip (reader.ReadUInt64())
                else skip (count * scalarBytes element)
            | kind -> skip (scalarBytes kind)
        if alignment = 0UL || alignment > 1_048_576UL || alignment &&& (alignment - 1UL) <> 0UL then invalid ()

        let mutable endOffset = 0UL
        for _ in 1..int tensors do
            skip (reader.ReadUInt64()) // tensor name
            let rank = reader.ReadUInt32()
            if rank = 0u || rank > 4u then invalid ()
            let mutable elements = 1UL
            for _ in 1..int rank do
                let dimension = reader.ReadUInt64()
                if dimension = 0UL || elements > UInt64.MaxValue / dimension then invalid ()
                elements <- elements * dimension
            let kind, offset = reader.ReadUInt32(), reader.ReadUInt64()
            if kind >= uint32 layouts.Length then invalid ()
            let block, bytes = layouts[int kind]
            if block = 0 || elements % uint64 block <> 0UL || offset > total then invalid ()
            let blocks = elements / uint64 block
            if blocks > (total - offset) / uint64 bytes then invalid ()
            endOffset <- max endOffset (offset + blocks * uint64 bytes)
        let header = uint64 stream.Position
        let start = (header + alignment - 1UL) / alignment * alignment
        if start > total || endOffset > total - start then invalid ()
        properties
