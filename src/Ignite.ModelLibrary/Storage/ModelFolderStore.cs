namespace Ignite.ModelLibrary.Storage;

public sealed class ModelFolderStore(string directory)
{
    public string[] ReadFolders()
    {
        var file = Path.Combine(directory, "folders.json");
        return File.Exists(file) ? JsonSettingsFile.Read<string[]>(file).Where(Path.IsPathFullyQualified).Distinct().ToArray() : [];
    }

    public void AddFolder(string folder)
    {
        var folders = ReadFolders().Append(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))).Distinct().ToArray();
        JsonSettingsFile.Write(Path.Combine(directory, "folders.json"), folders, replace: true);
    }
}
