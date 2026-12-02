using Velopack;
using Velopack.Sources;

namespace LoSpoof;

internal sealed class AppUpdater
{
    private const string RepositoryUrl = "https://github.com/LoDuur/LoRe";

    private readonly UpdateManager updateManager = new(new GithubSource(RepositoryUrl, null, false));
    private UpdateInfo? downloadedUpdate;

    public bool IsInstalled => updateManager.IsInstalled;

    public async Task<string?> DownloadLatestAsync()
    {
        if (!updateManager.IsInstalled)
        {
            return null;
        }

        var update = await updateManager.CheckForUpdatesAsync();
        if (update is null)
        {
            return null;
        }

        await updateManager.DownloadUpdatesAsync(update, null, CancellationToken.None);
        downloadedUpdate = update;
        return update.TargetFullRelease.Version.ToString();
    }

    public void ApplyAndRestart()
    {
        if (downloadedUpdate is { } update)
        {
            updateManager.ApplyUpdatesAndRestart(update.TargetFullRelease, Array.Empty<string>());
        }
    }
}
