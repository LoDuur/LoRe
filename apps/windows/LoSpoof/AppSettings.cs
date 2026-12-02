using System.Text.Json;

namespace LoSpoof;

internal sealed class AppSettings
{
    public const double DefaultLogHeight = 220;

    public bool IsLogOpen { get; set; }

    public double LogHeight { get; set; } = DefaultLogHeight;

    public static AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(AppPaths.SettingsFile)) ?? new AppSettings();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            AppPaths.WriteFileAtomically(AppPaths.SettingsFile, JsonSerializer.SerializeToUtf8Bytes(this));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
