using System.Collections.ObjectModel;
using System.Collections.Specialized;
using LoSpoof.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.ViewManagement;

namespace LoSpoof;

public sealed partial class LogPanel : UserControl
{
    private const double BarHeight = 32;
    private const double MinExpandedHeight = 120;
    private const double MaxHeightFraction = 0.7;
    private const double FollowTolerance = 24;
    private const string EmptyLogText = "No output yet. Logs appear here when a reupload runs.";
    private const string NoErrorsText = "No errors.";
    private static readonly TimeSpan SlideDuration = TimeSpan.FromMilliseconds(200);
    private static readonly UISettings SystemUISettings = new();

    private readonly ObservableCollection<LogEntry> errorEntries = [];
    private LogStore? log;
    private AppSettings? settings;
    private Storyboard? slideStoryboard;
    private bool isShowingErrorsOnly;
    private bool isFollowing = true;
    private bool isFollowPending;
    private double? dragStartHeight;
    private double dragStartY;

    public LogPanel()
    {
        InitializeComponent();
        Height = BarHeight;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public event Action<bool>? OpenChanged;

    public event Action? RestartRequested;

    public bool IsOpen => settings?.IsLogOpen ?? false;

    internal void Attach(LogStore logStore, AppSettings appSettings)
    {
        log = logStore;
        settings = appSettings;
        log.Entries.CollectionChanged += OnEntriesChanged;
        log.ErrorLogged += OnErrorLogged;
        LogRepeater.ItemsSource = log.Entries;
        ApplyOpenState(isAnimated: false);
        RefreshBodyState();
    }

    public void Toggle() => SetOpen(!IsOpen);

    public void SetOpen(bool isOpen)
    {
        if (settings is null || settings.IsLogOpen == isOpen)
        {
            return;
        }
        settings.IsLogOpen = isOpen;
        settings.Save();
        ApplyOpenState(isAnimated: true);
        OpenChanged?.Invoke(isOpen);
    }

    public void SetStatus(LogActivity activity, string statusLine, bool canRestart)
    {
        CollapsedDot.SetActivity(activity);
        HeaderDot.SetActivity(activity);
        StatusLineText.Text = statusLine;
        AutomationProperties.SetName(ExpandButton, $"Show log. {statusLine}");
        RestartButton.Visibility = canRestart ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        XamlRoot.Changed += OnXamlRootChanged;
        if (IsOpen)
        {
            Height = ExpandedHeight();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (XamlRoot is { } root)
        {
            root.Changed -= OnXamlRootChanged;
        }
        if (log is not null)
        {
            log.Entries.CollectionChanged -= OnEntriesChanged;
            log.ErrorLogged -= OnErrorLogged;
        }
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (IsOpen && dragStartHeight is null && slideStoryboard is null)
        {
            Height = ExpandedHeight();
        }
    }

    private double MaxExpandedHeight() =>
        Math.Max(MinExpandedHeight, (XamlRoot?.Size.Height ?? 600) * MaxHeightFraction);

    private double ExpandedHeight() =>
        Math.Clamp(settings?.LogHeight ?? AppSettings.DefaultLogHeight, MinExpandedHeight, MaxExpandedHeight());

    private void ApplyOpenState(bool isAnimated)
    {
        CollapsedBar.Visibility = IsOpen ? Visibility.Collapsed : Visibility.Visible;
        HeaderBar.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
        ResizeGrip.Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
        var targetHeight = IsOpen ? ExpandedHeight() : BarHeight;

        slideStoryboard?.Stop();
        slideStoryboard = null;
        if (!isAnimated || !SystemUISettings.AnimationsEnabled)
        {
            Height = targetHeight;
            return;
        }

        var animation = new DoubleAnimation
        {
            From = ActualHeight,
            To = targetHeight,
            Duration = SlideDuration,
            EnableDependentAnimation = true,
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
        };
        Storyboard.SetTarget(animation, this);
        Storyboard.SetTargetProperty(animation, nameof(Height));
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(slideStoryboard, storyboard))
            {
                return;
            }
            storyboard.Stop();
            slideStoryboard = null;
            Height = targetHeight;
        };
        slideStoryboard = storyboard;
        storyboard.Begin();
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs change)
    {
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when change.NewItems is not null:
                foreach (LogEntry entry in change.NewItems)
                {
                    if (entry.Level == LogLevel.Error)
                    {
                        errorEntries.Add(entry);
                    }
                }
                break;
            case NotifyCollectionChangedAction.Remove when change.OldItems is not null:
                foreach (LogEntry entry in change.OldItems)
                {
                    if (entry.Level == LogLevel.Error)
                    {
                        errorEntries.Remove(entry);
                    }
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                errorEntries.Clear();
                break;
        }

        RefreshBodyState();
        if (change.Action == NotifyCollectionChangedAction.Add && isFollowing)
        {
            ScrollToLatest();
        }
    }

    private void OnErrorLogged(string message) => Announcer.Announce(this, message);

    private IReadOnlyList<LogEntry> VisibleEntries =>
        isShowingErrorsOnly ? errorEntries : (IReadOnlyList<LogEntry>?)log?.Entries ?? [];

    private void RefreshBodyState()
    {
        var hasVisibleEntries = VisibleEntries.Count > 0;
        EmptyText.Visibility = hasVisibleEntries ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Text = isShowingErrorsOnly && log?.Entries.Count > 0 ? NoErrorsText : EmptyLogText;
        CopyButton.IsEnabled = hasVisibleEntries;
        ClearButton.IsEnabled = log?.Entries.Count > 0;
        JumpButton.Visibility = !isFollowing && hasVisibleEntries ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ScrollToLatest()
    {
        isFollowPending = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            LogScroller.UpdateLayout();
            LogScroller.ChangeView(null, LogScroller.ScrollableHeight, null, true);
            if (IsScrolledToBottom())
            {
                isFollowPending = false;
            }
        });
    }

    private bool IsScrolledToBottom() => LogScroller.VerticalOffset >= LogScroller.ScrollableHeight - FollowTolerance;

    private void OnScrollerViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (args.IsIntermediate)
        {
            return;
        }
        if (IsScrolledToBottom())
        {
            isFollowPending = false;
            isFollowing = true;
        }
        else if (!isFollowPending)
        {
            isFollowing = false;
        }
        RefreshBodyState();
    }

    private void OnJumpClick(object sender, RoutedEventArgs args)
    {
        isFollowing = true;
        RefreshBodyState();
        ScrollToLatest();
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs args)
    {
        isShowingErrorsOnly = FilterBox.SelectedIndex == 1;
        if (log is null)
        {
            return;
        }
        LogRepeater.ItemsSource = isShowingErrorsOnly ? errorEntries : log.Entries;
        isFollowing = true;
        RefreshBodyState();
        ScrollToLatest();
    }

    private void OnCopyClick(object sender, RoutedEventArgs args)
    {
        var package = new DataPackage();
        package.SetText(string.Join(Environment.NewLine, VisibleEntries.Select(entry => entry.CopyText)));
        Clipboard.SetContent(package);
    }

    private void OnClearClick(object sender, RoutedEventArgs args) => log?.Clear();

    private void OnExpandClick(object sender, RoutedEventArgs args) => SetOpen(true);

    private void OnCollapseClick(object sender, RoutedEventArgs args) => SetOpen(false);

    private void OnRestartClick(object sender, RoutedEventArgs args) => RestartRequested?.Invoke();

    private void OnGripPressed(object sender, PointerRoutedEventArgs args)
    {
        if (!IsOpen)
        {
            return;
        }
        slideStoryboard?.Stop();
        slideStoryboard = null;
        ResizeGrip.CapturePointer(args.Pointer);
        dragStartY = args.GetCurrentPoint(null).Position.Y;
        dragStartHeight = ActualHeight;
        args.Handled = true;
    }

    private void OnGripMoved(object sender, PointerRoutedEventArgs args)
    {
        if (dragStartHeight is not double startHeight)
        {
            return;
        }
        var pointerY = args.GetCurrentPoint(null).Position.Y;
        Height = Math.Clamp(startHeight - (pointerY - dragStartY), MinExpandedHeight, MaxExpandedHeight());
        args.Handled = true;
    }

    private void OnGripReleased(object sender, PointerRoutedEventArgs args)
    {
        ResizeGrip.ReleasePointerCapture(args.Pointer);
        FinishDrag();
    }

    private void OnGripCaptureLost(object sender, PointerRoutedEventArgs args) => FinishDrag();

    private void FinishDrag()
    {
        if (dragStartHeight is null || settings is null)
        {
            return;
        }
        dragStartHeight = null;
        settings.LogHeight = Height;
        settings.Save();
    }
}
