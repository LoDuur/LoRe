namespace LoSpoof;

internal static class CrashLog
{
    public static string FilePath { get; } = Path.Combine(AppPaths.DataDirectory, "crash.log");

    public static void Write(Exception error)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
