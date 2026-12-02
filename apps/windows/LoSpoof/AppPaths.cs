namespace LoSpoof;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LoSpoof");

    public static string AccountsDirectory { get; } = Path.Combine(DataDirectory, "accounts");

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");

    public static string LoginBrowserDirectory { get; } = Path.Combine(Path.GetTempPath(), "LoSpoof-WebView2");

    public static string IconFile { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "LoSpoof.ico");

    public static void WriteFileAtomically(string path, byte[] contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        File.WriteAllBytes(temporaryPath, contents);
        File.Move(temporaryPath, path, overwrite: true);
    }
}
