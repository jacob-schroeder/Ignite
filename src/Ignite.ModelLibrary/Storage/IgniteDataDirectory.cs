namespace Ignite.ModelLibrary.Storage;

public static class IgniteDataDirectory
{
    public static string DefaultPath
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("IGNITE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)) return configured;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var root = OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Application Support")
                : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(root, "Ignite");
        }
    }
}
