using System.Text.Json;
using System.Text.Json.Serialization;

namespace LoSpoof.Core;

public enum AudioQuotaState
{
    Loading,
    Loaded,
    Failed,
    ReloginNeeded,
}

public sealed record AudioQuotaStatus(AudioQuotaState State, int Used, int Capacity, long? ResetsAt, string? Error)
{
    public int Remaining => Math.Max(Capacity - Used, 0);

    public DateTimeOffset? ResetsAtDate => ResetsAt is long seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
}

public sealed record AccountSummary(
    long UserId,
    string Username,
    string DisplayName,
    bool HasApiKey,
    bool IsActive,
    AudioQuotaStatus? AudioQuota)
{
    public string Name => string.IsNullOrEmpty(DisplayName) ? Username : DisplayName;
}

public sealed record EngineStatus(string Version, bool IsBusy, IReadOnlyList<AccountSummary> Accounts);

public sealed record PluginLatest(string Latest, bool UpdateAvailable);

public sealed record PluginInstallResult(string Installed);

public sealed record EngineErrorBody(string Error);

public static class EngineJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
