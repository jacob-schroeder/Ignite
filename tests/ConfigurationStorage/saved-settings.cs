#:project ../../src/Ignite.ModelLibrary/Ignite.ModelLibrary.csproj
#:property PublishAot=false

using System.Text.Json;
using System.Text.Json.Nodes;
using Ignite.ModelLibrary.Storage;

// Verify that existing installations can keep their profiles and watched folders after a refactor.
var data = Directory.CreateTempSubdirectory("ignite-saved-settings-");
try
{
    var store = new LaunchProfileStore(data.FullName);
    Directory.CreateDirectory(store.ProfilesDirectory);
    const string previousId = "04402b1537c1464ab9cab6fe9b748ecd";
    var previous = JsonNode.Parse("""
        { "id": "04402b1537c1464ab9cab6fe9b748ecd", "name": "Local coding",
          "buildId": "installed-build", "engine": "Splash", "useDraft": true,
          "persistentCache": true, "contextSize": 4096 }
        """)!;
    File.WriteAllText(Path.Combine(store.ProfilesDirectory, previousId + ".json"), previous.ToJsonString());
    var loaded = store.ReadProfiles([]).Single();
    if (loaded != new SavedLaunchProfile(previousId, "Local coding", "installed-build", "Splash", true, true, 4096))
        throw new InvalidDataException("The saved launch settings changed during loading.");

    var next = loaded with { Id = Guid.NewGuid().ToString("N") };
    store.Save(next);
    var written = JsonNode.Parse(File.ReadAllText(Path.Combine(store.ProfilesDirectory, next.Id + ".json")));
    previous["id"] = next.Id;
    if (!JsonNode.DeepEquals(previous, written)) throw new InvalidDataException("The profile file format changed.");

    var original = Path.Combine(data.FullName, "model-weights");
    var extra = Path.Combine(data.FullName, "other-weights");
    File.WriteAllText(Path.Combine(data.FullName, "folders.json"), JsonSerializer.Serialize(new[] { original }));
    var folders = new ModelFolderStore(data.FullName);
    folders.AddFolder(extra);
    if (!folders.ReadFolders().SequenceEqual([original, extra])) throw new InvalidDataException("Lost saved model folders.");
    Console.WriteLine("Passed compatibility checks for saved launch profiles and model folders.");
}
finally
{
    data.Delete(recursive: true);
}
