using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using LoSpoof.Core;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace LoSpoof;

public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 560;
    private const int DefaultHeight = 680;
    private static readonly TimeSpan UndoRemovalDuration = TimeSpan.FromSeconds(5);

    private readonly EngineController engine;
    private readonly AppSettings settings = AppSettings.Load();
    private readonly AppUpdater updater = new();
    private readonly ObservableCollection<AccountItem> accounts = [];
    private readonly HashSet<long> removingAccountIds = [];
    private readonly DispatcherTimerWrapper removalTimer;
    private readonly AccountActions accountActions;
    private AccountItem? accountPendingRemoval;
    private bool isSyncingSelection;
    private bool isInstallingPlugin;

    public MainWindow()
    {
        InitializeComponent();
        engine = new EngineController(DispatcherQueue);
        removalTimer = new DispatcherTimerWrapper(UndoRemovalDuration, CommitPendingRemoval);
        accountActions = new AccountActions(ScheduleRemoval, RefreshQuota);

        AccountList.ItemsSource = accounts;
        LogDrawer.Attach(engine.Log, settings);
        LogDrawer.OpenChanged += isOpen => LogToggle.IsChecked = isOpen;
        LogDrawer.RestartRequested += () => _ = engine.StartAsync();
        LogToggle.IsChecked = LogDrawer.IsOpen;

        engine.Changed += Render;
        engine.Log.PropertyChanged += (_, _) => RenderStatus();
        engine.Log.Entries.CollectionChanged += (_, _) => RenderStatus();
        Closed += OnClosed;

        ConfigureWindow();
        Render();
        _ = StartAsync();
    }

    public void BringToFront() => Activate();

    private void ConfigureWindow()
    {
        AppWindow.SetIcon(AppPaths.IconFile);
        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));
    }

    private async Task StartAsync()
    {
        await engine.StartAsync();
        await CheckForUpdatesAsync(isUserInitiated: false);
    }

    private void Render()
    {
        SyncAccounts();
        var isRunning = engine.State == EngineState.Running;
        AddAccountButton.IsEnabled = isRunning;
        EmptyAddAccountButton.IsEnabled = isRunning;
        InstallPluginButton.IsEnabled = isRunning && !isInstallingPlugin;
        InstallPluginButton.Label = isInstallingPlugin ? "Installing…" : "Install plugin";
        if (engine.PluginLatest is { } latest)
        {
            ToolTipService.SetToolTip(InstallPluginButton, $"Install LoSpoof plugin {latest.Latest} into Roblox Studio");
        }
        RenderStatus();
    }

    private void RenderStatus()
    {
        var activity = engine.State switch
        {
            EngineState.Running => engine.Log.Activity,
            EngineState.Starting => LogActivity.Busy,
            _ => LogActivity.Error,
        };
        LogDrawer.SetStatus(activity, StatusLine(), engine.State == EngineState.Failed);
    }

    private string StatusLine()
    {
        if (engine.Log.Entries.Count > 0)
        {
            return engine.Log.Entries[^1].Message;
        }
        return engine.State switch
        {
            EngineState.Running => $"Ready on port {EngineController.Port}",
            EngineState.Starting => "Starting engine…",
            EngineState.Stopped => "Engine stopped",
            _ => engine.FailureReason ?? "The LoSpoof engine stopped.",
        };
    }

    private void SyncAccounts()
    {
        var visibleAccounts = engine.Accounts
            .Where(account => account.UserId != accountPendingRemoval?.UserId && !removingAccountIds.Contains(account.UserId))
            .ToList();

        for (var index = accounts.Count - 1; index >= 0; index--)
        {
            if (!visibleAccounts.Exists(account => account.UserId == accounts[index].UserId))
            {
                accounts.RemoveAt(index);
            }
        }

        for (var index = 0; index < visibleAccounts.Count; index++)
        {
            var summary = visibleAccounts[index];
            var existingIndex = IndexOfAccount(summary.UserId);
            if (existingIndex < 0)
            {
                accounts.Insert(index, new AccountItem(summary, accountActions));
                continue;
            }
            if (existingIndex != index)
            {
                accounts.Move(existingIndex, index);
            }
            accounts[index].Update(summary);
        }

        EmptyState.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SyncSelection();
    }

    private int IndexOfAccount(long userId)
    {
        for (var index = 0; index < accounts.Count; index++)
        {
            if (accounts[index].UserId == userId)
            {
                return index;
            }
        }
        return -1;
    }

    private void SyncSelection()
    {
        isSyncingSelection = true;
        AccountList.SelectedItem = accounts.FirstOrDefault(account => account.IsActive);
        isSyncingSelection = false;
    }

    private void OnAccountSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (isSyncingSelection)
        {
            return;
        }
        if (AccountList.SelectedItem is not AccountItem selectedAccount)
        {
            SyncSelection();
            return;
        }
        if (!selectedAccount.IsActive)
        {
            _ = PerformAsync(() => engine.SetActiveAsync(selectedAccount.UserId));
        }
    }

    private void RefreshQuota(AccountItem account) => _ = PerformAsync(() => engine.RefreshAudioQuotaAsync(account.UserId));

    private void ScheduleRemoval(AccountItem account)
    {
        CommitPendingRemoval();
        accountPendingRemoval = account;
        RemovalInfoBar.IsOpen = true;
        Announcer.Announce(RootGrid, "Account removed");
        removalTimer.Restart();
        SyncAccounts();
    }

    private void OnUndoRemovalClick(object sender, RoutedEventArgs args)
    {
        removalTimer.Stop();
        accountPendingRemoval = null;
        RemovalInfoBar.IsOpen = false;
        SyncAccounts();
    }

    private void CommitPendingRemoval()
    {
        removalTimer.Stop();
        if (accountPendingRemoval is not { } account)
        {
            return;
        }
        accountPendingRemoval = null;
        RemovalInfoBar.IsOpen = false;
        removingAccountIds.Add(account.UserId);
        _ = RemoveAccountAsync(account.UserId);
    }

    private async Task RemoveAccountAsync(long userId)
    {
        await PerformAsync(() => engine.RemoveAccountAsync(userId));
        removingAccountIds.Remove(userId);
        SyncAccounts();
    }

    private async void OnAddAccountClick(object sender, RoutedEventArgs args)
    {
        var dialog = new AddAccountDialog(engine) { XamlRoot = Content.XamlRoot };
        await dialog.ShowAsync();
    }

    private async void OnInstallPluginClick(object sender, RoutedEventArgs args)
    {
        isInstallingPlugin = true;
        Render();
        await PerformAsync(async () =>
        {
            var version = await engine.InstallLatestPluginAsync();
            engine.Log.Append(LogLevel.Success, $"Installed LoSpoof plugin {version} into Roblox Studio.");
        });
        isInstallingPlugin = false;
        Render();
    }

    private void OnLogToggleClick(object sender, RoutedEventArgs args) => LogDrawer.SetOpen(LogToggle.IsChecked == true);

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs args) => await CheckForUpdatesAsync(isUserInitiated: true);

    private async Task CheckForUpdatesAsync(bool isUserInitiated)
    {
        if (!updater.IsInstalled)
        {
            if (isUserInitiated)
            {
                ShowUpdateMessage("Updates", "Updates only work in the installed app.", canRestart: false);
            }
            return;
        }

        try
        {
            if (await updater.DownloadLatestAsync() is { } version)
            {
                ShowUpdateMessage("Update ready", $"LoSpoof {version} is ready to install.", canRestart: true);
            }
            else if (isUserInitiated)
            {
                ShowUpdateMessage("Updates", "LoSpoof is up to date.", canRestart: false);
            }
        }
        catch (Exception error)
        {
            engine.Log.Append(LogLevel.Warning, $"Couldn't check for updates: {error.Message}");
            if (isUserInitiated)
            {
                ShowUpdateMessage("Updates", $"Couldn't check for updates: {error.Message}", canRestart: false);
            }
        }
    }

    private void ShowUpdateMessage(string title, string message, bool canRestart)
    {
        UpdateInfoBar.Title = title;
        UpdateInfoBar.Message = message;
        UpdateInfoBar.Severity = InfoBarSeverity.Informational;
        RestartToUpdateButton.Visibility = canRestart ? Visibility.Visible : Visibility.Collapsed;
        UpdateInfoBar.IsOpen = true;
    }

    private void OnRestartToUpdateClick(object sender, RoutedEventArgs args)
    {
        engine.Stop();
        updater.ApplyAndRestart();
    }

    private async Task PerformAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception error)
        {
            engine.Log.Append(LogLevel.Error, error.Message);
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        removalTimer.Stop();
        engine.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr windowHandle);
}
