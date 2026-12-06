namespace Ignite.Models.Discovery.Storage

open System
open System.IO
open System.Text.Json

module internal ModelFiles =
    let pathComparer = if OperatingSystem.IsWindows() then StringComparer.OrdinalIgnoreCase else StringComparer.Ordinal

    let tryRead read =
        try Some (read ())
        with
        | :? IOException | :? UnauthorizedAccessException | :? JsonException
        | :? ArgumentException | :? InvalidDataException | :? OverflowException
        | :? InvalidOperationException | :? FormatException -> None

    let entries (dir: string) =
        tryRead (fun () -> Directory.GetFileSystemEntries(dir) |> Array.sort)
        |> Option.defaultValue [||]

    let subdirectories dir = entries dir |> Array.filter Directory.Exists

    let fileSize path =
        // A FileInfo on a symlink reports its link length on Unix.
        tryRead (fun () ->
            let info = FileInfo(path)
            let target = if info.LinkTarget = null then info else info.ResolveLinkTarget(true) :?> FileInfo
            target.Length) |> Option.defaultValue -1L

    let canonicalPath (path: string) =
        let full = Path.GetFullPath(path)
        let rec resolved (p: string) =
            let parent = Path.GetDirectoryName(p)
            if String.IsNullOrEmpty(parent) || parent = p then p else
            let absolute = Path.Combine(resolved parent, Path.GetFileName(p))
            let info: FileSystemInfo =
                if Directory.Exists(absolute) then DirectoryInfo(absolute) else FileInfo(absolute)
            if info.LinkTarget = null then absolute else resolved (info.ResolveLinkTarget(true).FullName)
        resolved full

    let hasContent path = fileSize path > 0L
