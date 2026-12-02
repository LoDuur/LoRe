using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LoSpoof.Core;
using Microsoft.UI.Dispatching;

namespace LoSpoof;

internal enum EngineState
{
    Stopped,
    Starting,
    Running,
    Failed,
}

internal sealed class EngineException(string message) : Exception(message);

internal sealed class EngineController : IDisposable
{
    public const int Port = 38073;
    private const string EngineFileName = "lospoof-engine.exe";
    private const string TokenHeader = "X-LoSpoof-Token";
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(2);

    private readonly DispatcherQueue dispatcherQueue;
    private readonly KillOnCloseJob engineJob = new();
    private readonly string controlToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly HttpClient httpClient = new()
    {
        BaseAddress = new Uri($"http://127.0.0.1:{Port}"),
        Timeout = TimeSpan.FromSeconds(60),
    };

    private Process? process;
    private CancellationTokenSource? statusPolling;

    public EngineController(DispatcherQueue dispatcherQueue)
    {
        this.dispatcherQueue = dispatcherQueue;
    }

    public event Action? Changed;

    public LogStore Log { get; } = new();

    public EngineState State { get; private set; } = EngineState.Stopped;

    public string? FailureReason { get; private set; }

    public bool IsBusy { get; private set; }

    public IReadOnlyList<AccountSummary> Accounts { get; private set; } = [];

    public PluginLatest? PluginLatest { get; private set; }

    private string LastLogLine => Log.Entries.Count > 0 ? Log.Entries[^1].Message : "";

    public async Task StartAsync()
    {
        if (State is EngineState.Starting or EngineState.Running)
        {
            return;
        }
        SetState(EngineState.Starting);

        try
        {
            LaunchProcess();
            await WaitUntilReadyAsync();
            SetState(EngineState.Running);
            await RestoreAccountsAsync();
            StartStatusPolling();
            PluginLatest = await TryGetAsync<PluginLatest>("/plugin/latest?current=0.0.0", isAuthorized: false);
            Changed?.Invoke();
        }
        catch (Exception error)
        {
            Stop();
            Fail(error.Message);
            Log.Append(LogLevel.Error, error.Message);
        }
    }

    public void Stop()
    {
        statusPolling?.Cancel();
        statusPolling?.Dispose();
        statusPolling = null;

        if (process is { } runningProcess)
        {
            process = null;
            runningProcess.Exited -= OnProcessExited;
            try
            {
                if (!runningProcess.HasExited)
                {
                    runningProcess.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
            }
            runningProcess.Dispose();
        }
        SetState(EngineState.Stopped);
    }

    public async Task AddAccountAsync(string cookie, string apiKey)
    {
        var added = await SendAsync<AccountSummary>(HttpMethod.Post, "/control/accounts", new { cookie, apiKey });
        AccountStore.Save(new StoredAccount(added.UserId, cookie, apiKey));
        await RefreshStatusAsync();
    }

    public async Task RemoveAccountAsync(long userId)
    {
        await SendAsync<List<AccountSummary>>(HttpMethod.Delete, $"/control/accounts/{userId}");
        AccountStore.Delete(userId);
        await RefreshStatusAsync();
    }

    public async Task SetActiveAsync(long userId)
    {
        await SendAsync<List<AccountSummary>>(HttpMethod.Post, "/control/active", new { userId });
        await RefreshStatusAsync();
    }

    public async Task RefreshAudioQuotaAsync(long userId)
    {
        await SendAsync<List<AccountSummary>>(HttpMethod.Post, $"/control/accounts/{userId}/audio-quota");
        await RefreshStatusAsync();
    }

    public async Task<string> InstallLatestPluginAsync()
    {
        var result = await SendAsync<PluginInstallResult>(HttpMethod.Post, "/plugin/update", isAuthorized: false);
        return result.Installed;
    }

    public void Dispose()
    {
        Stop();
        httpClient.Dispose();
        engineJob.Dispose();
    }

    private void LaunchProcess()
    {
        var enginePath = Path.Combine(AppContext.BaseDirectory, EngineFileName);
        if (!File.Exists(enginePath))
        {
            throw new EngineException("The LoSpoof engine is missing from the app folder.");
        }
        Directory.CreateDirectory(AppPaths.DataDirectory);

        var startInfo = new ProcessStartInfo(enginePath)
        {
            WorkingDirectory = AppPaths.DataDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.Environment["LOSPOOF_CONTROL_TOKEN"] = controlToken;
        startInfo.Environment["LOSPOOF_PORT"] = Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

        var newProcess = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        newProcess.OutputDataReceived += OnEngineOutput;
        newProcess.ErrorDataReceived += OnEngineOutput;
        newProcess.Exited += OnProcessExited;
        newProcess.Start();
        engineJob.Add(newProcess);
        newProcess.BeginOutputReadLine();
        newProcess.BeginErrorReadLine();
        process = newProcess;
    }

    private void OnEngineOutput(object sender, DataReceivedEventArgs line)
    {
        if (line.Data is not { } text)
        {
            return;
        }
        dispatcherQueue.TryEnqueue(() => Log.AppendEngineLine(text));
    }

    private void OnProcessExited(object? sender, EventArgs args)
    {
        dispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(sender, process))
            {
                return;
            }
            statusPolling?.Cancel();
            process?.Dispose();
            process = null;
            Fail(string.IsNullOrEmpty(LastLogLine) ? "The LoSpoof engine stopped." : LastLogLine);
            Log.Append(LogLevel.Error, "The LoSpoof engine stopped.");
        });
    }

    private async Task WaitUntilReadyAsync()
    {
        var deadline = DateTime.UtcNow + ReadyTimeout;
        while (DateTime.UtcNow < deadline && process is { HasExited: false })
        {
            if (await TryGetAsync<EngineStatus>("/control/status") is { } status)
            {
                Apply(status);
                return;
            }
            await Task.Delay(200);
        }
        throw new EngineException(string.IsNullOrEmpty(LastLogLine)
            ? "The LoSpoof engine did not start."
            : $"The LoSpoof engine did not start: {LastLogLine}");
    }

    private async Task RestoreAccountsAsync()
    {
        IReadOnlyList<StoredAccount> storedAccounts;
        try
        {
            var (accounts, errors) = AccountStore.LoadAll();
            storedAccounts = accounts;
            foreach (var error in errors)
            {
                Log.Append(LogLevel.Error, error);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Append(LogLevel.Error, error.Message);
            return;
        }

        foreach (var account in storedAccounts)
        {
            try
            {
                await SendAsync<AccountSummary>(HttpMethod.Post, "/control/accounts", new { cookie = account.Cookie, apiKey = account.ApiKey });
            }
            catch (Exception error) when (error is EngineException or HttpRequestException or TaskCanceledException or JsonException)
            {
                Log.Append(LogLevel.Error, $"Account {account.UserId}: {error.Message}");
            }
        }
        await RefreshStatusAsync();
    }

    private void StartStatusPolling()
    {
        statusPolling?.Cancel();
        statusPolling = new CancellationTokenSource();
        _ = PollStatusAsync(statusPolling.Token);
    }

    private async Task PollStatusAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(StatusInterval, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await RefreshStatusAsync();
        }
    }

    private async Task RefreshStatusAsync()
    {
        if (await TryGetAsync<EngineStatus>("/control/status") is { } status)
        {
            Apply(status);
        }
    }

    private void Apply(EngineStatus status)
    {
        if (status.IsBusy != IsBusy)
        {
            Log.SetRunning(status.IsBusy);
        }
        IsBusy = status.IsBusy;
        Accounts = status.Accounts;
        Changed?.Invoke();
    }

    private void SetState(EngineState state)
    {
        State = state;
        if (state != EngineState.Failed)
        {
            FailureReason = null;
        }
        Changed?.Invoke();
    }

    private void Fail(string reason)
    {
        State = EngineState.Failed;
        FailureReason = reason;
        Changed?.Invoke();
    }

    private async Task<T?> TryGetAsync<T>(string path, bool isAuthorized = true) where T : class
    {
        try
        {
            return await SendAsync<T>(HttpMethod.Get, path, isAuthorized: isAuthorized);
        }
        catch (Exception error) when (error is EngineException or HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, bool isAuthorized = true)
    {
        if (process is not { HasExited: false })
        {
            throw new EngineException("The LoSpoof engine is not running.");
        }

        using var request = new HttpRequestMessage(method, path);
        if (isAuthorized)
        {
            request.Headers.Add(TokenHeader, controlToken);
        }
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: EngineJson.Options);
        }

        using var response = await httpClient.SendAsync(request);
        var responseText = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new EngineException(ErrorMessage(responseText) ?? response.ReasonPhrase ?? $"HTTP {(int)response.StatusCode}");
        }
        return JsonSerializer.Deserialize<T>(responseText, EngineJson.Options)
            ?? throw new EngineException("The LoSpoof engine sent an empty response.");
    }

    private static string? ErrorMessage(string responseText)
    {
        try
        {
            return JsonSerializer.Deserialize<EngineErrorBody>(responseText, EngineJson.Options)?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
