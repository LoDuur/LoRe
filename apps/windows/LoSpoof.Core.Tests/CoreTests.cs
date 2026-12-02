using System.Text.Json;
using LoSpoof.Core;

namespace LoSpoof.Core.Tests;

public class LogStoreTests
{
    [Fact]
    public void EngineLinesKeepLevelAndDropEscapes()
    {
        var log = new LogStore();
        log.AppendEngineLine("\u001b[31mFailed to upload\u001b[0m");
        log.AppendEngineLine("\u001b[33mAudio quota is unknown.\u001b[0m");
        log.AppendEngineLine("\u001b[32mDone\u001b[0m");
        log.AppendEngineLine("Reuploading sounds...");
        log.AppendEngineLine("\u001b[H\u001b[2J");
        log.AppendEngineLine("\f");

        Assert.Equal(
            [LogLevel.Error, LogLevel.Warning, LogLevel.Success, LogLevel.Info],
            log.Entries.Select(entry => entry.Level));
        Assert.Equal("Failed to upload", log.Entries[0].Message);
    }

    [Fact]
    public void BufferDropsOldestBeyondCap()
    {
        var log = new LogStore();
        for (var index = 0; index < LogStore.MaxEntries + 10; index++)
        {
            log.Append(LogLevel.Info, $"line {index}");
        }

        Assert.Equal(LogStore.MaxEntries, log.Entries.Count);
        Assert.Equal("line 10", log.Entries[0].Message);
    }

    [Fact]
    public void ActivityFollowsRunsAndErrors()
    {
        var log = new LogStore();
        var announcedErrors = new List<string>();
        log.ErrorLogged += announcedErrors.Add;

        log.SetRunning(true);
        Assert.Equal(LogActivity.Busy, log.Activity);
        log.SetRunning(false);
        Assert.Equal(LogActivity.Done, log.Activity);

        log.Append(LogLevel.Info, "info is not announced");
        log.Append(LogLevel.Error, "boom");
        Assert.Equal(LogActivity.Error, log.Activity);
        Assert.Equal(["boom"], announcedErrors);

        log.SetRunning(false);
        Assert.Equal(LogActivity.Error, log.Activity);
        log.Clear();
        Assert.Equal(LogActivity.Idle, log.Activity);
        Assert.Empty(log.Entries);
    }
}

public class QuotaTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LoadedQuotaShowsRemainingAndTone()
    {
        var healthy = QuotaText.Present(new AudioQuotaStatus(AudioQuotaState.Loaded, 3, 10, null, null), Now);
        Assert.Equal("Audio 7 / 10", healthy.Text);
        Assert.Equal(QuotaTone.Normal, healthy.Tone);

        var low = QuotaText.Present(new AudioQuotaStatus(AudioQuotaState.Loaded, 8, 10, null, null), Now);
        Assert.Equal(QuotaTone.Low, low.Tone);

        var resetsAt = Now.AddDays(3).AddHours(2).ToUnixTimeSeconds();
        var empty = QuotaText.Present(new AudioQuotaStatus(AudioQuotaState.Loaded, 10, 10, resetsAt, null), Now);
        Assert.Equal("Audio 0 / 10 · resets in 4d", empty.Text);
        Assert.Equal(QuotaTone.Empty, empty.Tone);
    }

    [Fact]
    public void OtherStatesHaveDistinctText()
    {
        Assert.True(QuotaText.Present(null, Now).IsLoading);
        Assert.Equal("Audio ? / ?", QuotaText.Present(new AudioQuotaStatus(AudioQuotaState.Failed, 0, 0, null, "boom"), Now).Text);
        Assert.Equal("Re-login needed", QuotaText.Present(new AudioQuotaStatus(AudioQuotaState.ReloginNeeded, 0, 0, null, null), Now).Text);
        Assert.Equal("1m", QuotaText.ShortDuration(TimeSpan.FromSeconds(5)));
        Assert.Equal("2h", QuotaText.ShortDuration(TimeSpan.FromMinutes(61)));
    }
}

public class EngineJsonTests
{
    [Fact]
    public void DecodesEngineStatus()
    {
        const string json = """
            {"version":"2.0.0","isBusy":true,"accounts":[
              {"userId":1,"username":"builder","displayName":"","hasApiKey":false,"isActive":true,
               "audioQuota":{"state":"reloginNeeded","used":0,"capacity":0,"error":"Re-login needed"}},
              {"userId":2,"username":"other","displayName":"Other","hasApiKey":true,"isActive":false}
            ]}
            """;

        var status = JsonSerializer.Deserialize<EngineStatus>(json, EngineJson.Options);

        Assert.NotNull(status);
        Assert.True(status.IsBusy);
        Assert.Equal("builder", status.Accounts[0].Name);
        Assert.Equal(AudioQuotaState.ReloginNeeded, status.Accounts[0].AudioQuota?.State);
        Assert.Null(status.Accounts[1].AudioQuota);
        Assert.Equal("Other", status.Accounts[1].Name);
    }
}
