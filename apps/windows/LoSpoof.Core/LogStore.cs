using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LoSpoof.Core;

public enum LogLevel
{
    Info,
    Success,
    Warning,
    Error,
}

public enum LogActivity
{
    Idle,
    Busy,
    Error,
    Done,
}

public sealed record LogEntry(long Id, DateTimeOffset Date, LogLevel Level, string Message)
{
    public string Timestamp => Date.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public string LevelLabel => Level switch
    {
        LogLevel.Success => "ok",
        LogLevel.Warning => "warn",
        LogLevel.Error => "error",
        _ => "info",
    };

    public string CopyText => $"{Timestamp} {LevelLabel} {Message}";
}

public sealed partial class LogStore : INotifyPropertyChanged
{
    public const int MaxEntries = 5000;
    private static readonly TimeSpan DoneDisplayDuration = TimeSpan.FromSeconds(3);

    private long nextEntryId;
    private CancellationTokenSource? doneReset;
    private LogActivity activity = LogActivity.Idle;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event Action<string>? ErrorLogged;

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public LogActivity Activity
    {
        get => activity;
        private set
        {
            if (activity == value)
            {
                return;
            }
            activity = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Activity)));
        }
    }

    public void Append(LogLevel level, string message)
    {
        var trimmedMessage = message.Trim();
        if (trimmedMessage.Length == 0)
        {
            return;
        }

        Entries.Add(new LogEntry(nextEntryId++, DateTimeOffset.Now, level, trimmedMessage));
        while (Entries.Count > MaxEntries)
        {
            Entries.RemoveAt(0);
        }

        if (level == LogLevel.Error)
        {
            CancelDoneReset();
            Activity = LogActivity.Error;
            ErrorLogged?.Invoke(trimmedMessage);
        }
    }

    public void AppendEngineLine(string rawLine) => Append(LevelOfEngineLine(rawLine), AnsiEscape().Replace(rawLine, ""));

    public void Clear()
    {
        Entries.Clear();
        if (Activity == LogActivity.Error)
        {
            Activity = LogActivity.Idle;
        }
    }

    public void SetRunning(bool isRunning)
    {
        CancelDoneReset();
        if (isRunning)
        {
            Activity = LogActivity.Busy;
            return;
        }
        if (Activity != LogActivity.Busy)
        {
            return;
        }

        Activity = LogActivity.Done;
        doneReset = new CancellationTokenSource();
        _ = ReturnToIdleAfterDoneAsync(doneReset.Token);
    }

    private async Task ReturnToIdleAfterDoneAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(DoneDisplayDuration, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (Activity == LogActivity.Done)
        {
            Activity = LogActivity.Idle;
        }
    }

    private void CancelDoneReset()
    {
        doneReset?.Cancel();
        doneReset?.Dispose();
        doneReset = null;
    }

    private static LogLevel LevelOfEngineLine(string line)
    {
        if (line.Contains("\u001b[31m", StringComparison.Ordinal))
        {
            return LogLevel.Error;
        }
        if (line.Contains("\u001b[33m", StringComparison.Ordinal))
        {
            return LogLevel.Warning;
        }
        if (line.Contains("\u001b[32m", StringComparison.Ordinal))
        {
            return LogLevel.Success;
        }
        return LogLevel.Info;
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex AnsiEscape();
}
