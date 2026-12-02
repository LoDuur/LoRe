using System.Globalization;

namespace LoSpoof.Core;

public enum QuotaTone
{
    Normal,
    Low,
    Empty,
    Muted,
    Caution,
}

public sealed record QuotaPresentation(string Text, QuotaTone Tone, string ToolTip, string AccessibleName, bool IsLoading);

public static class QuotaText
{
    public const string LoadingPlaceholder = "Audio 00 / 00";

    public static QuotaPresentation Present(AudioQuotaStatus? quota, DateTimeOffset now)
    {
        return quota switch
        {
            { State: AudioQuotaState.Loaded } loaded => PresentLoaded(loaded, now),
            { State: AudioQuotaState.Failed } failed => new QuotaPresentation(
                "Audio ? / ?",
                QuotaTone.Muted,
                $"{failed.Error ?? "Couldn't load the audio quota."} Click to retry.",
                "Audio quota unavailable",
                IsLoading: false),
            { State: AudioQuotaState.ReloginNeeded } => new QuotaPresentation(
                "Re-login needed",
                QuotaTone.Caution,
                "This account's login expired. Remove it and add it again.",
                "Audio quota: re-login needed",
                IsLoading: false),
            { Capacity: > 0 } refreshing => new QuotaPresentation(Summary(refreshing), QuotaTone.Normal, "Loading audio quota…", "Audio quota loading", IsLoading: true),
            _ => new QuotaPresentation(LoadingPlaceholder, QuotaTone.Normal, "Loading audio quota…", "Audio quota loading", IsLoading: true),
        };
    }

    public static string ShortDuration(TimeSpan remaining)
    {
        var seconds = Math.Max(remaining.TotalSeconds, 0);
        if (seconds >= 86_400)
        {
            return $"{Math.Ceiling(seconds / 86_400)}d";
        }
        if (seconds >= 3_600)
        {
            return $"{Math.Ceiling(seconds / 3_600)}h";
        }
        return $"{Math.Max(Math.Ceiling(seconds / 60), 1)}m";
    }

    private static QuotaPresentation PresentLoaded(AudioQuotaStatus quota, DateTimeOffset now)
    {
        var text = quota.Capacity > 0 ? Summary(quota) : LoadingPlaceholder;
        if (quota.Remaining == 0 && quota.ResetsAtDate is DateTimeOffset resetsAt)
        {
            text = $"{text} · resets in {ShortDuration(resetsAt - now)}";
        }

        var tone = quota.Remaining switch
        {
            0 => QuotaTone.Empty,
            <= 2 => QuotaTone.Low,
            _ => QuotaTone.Normal,
        };
        var toolTip = quota.ResetsAtDate is DateTimeOffset resetDate
            ? $"Resets {resetDate.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)}. Click to refresh."
            : "Click to refresh";
        return new QuotaPresentation(
            text,
            tone,
            toolTip,
            $"Audio quota: {quota.Remaining} of {quota.Capacity} remaining",
            IsLoading: false);
    }

    private static string Summary(AudioQuotaStatus quota) => $"Audio {quota.Remaining} / {quota.Capacity}";
}
