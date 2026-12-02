using System.ComponentModel;
using LoSpoof.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;

namespace LoSpoof;

public sealed partial class AccountRow : UserControl
{
    public static readonly DependencyProperty AccountProperty = DependencyProperty.Register(
        nameof(Account),
        typeof(AccountItem),
        typeof(AccountRow),
        new PropertyMetadata(null, OnAccountChanged));

    private static readonly TimeSpan CopiedFeedbackDuration = TimeSpan.FromSeconds(1.2);

    private readonly DispatcherTimerWrapper copiedReset;

    public AccountRow()
    {
        InitializeComponent();
        copiedReset = new DispatcherTimerWrapper(CopiedFeedbackDuration, ShowUserId);
        Unloaded += (_, _) => copiedReset.Stop();
    }

    public AccountItem? Account
    {
        get => (AccountItem?)GetValue(AccountProperty);
        set => SetValue(AccountProperty, value);
    }

    private static void OnAccountChanged(DependencyObject owner, DependencyPropertyChangedEventArgs change)
    {
        var row = (AccountRow)owner;
        if (change.OldValue is AccountItem oldAccount)
        {
            oldAccount.PropertyChanged -= row.OnAccountPropertyChanged;
        }
        if (change.NewValue is AccountItem newAccount)
        {
            newAccount.PropertyChanged += row.OnAccountPropertyChanged;
        }
        row.copiedReset.Stop();
        row.Render();
    }

    private void OnAccountPropertyChanged(object? sender, PropertyChangedEventArgs change) => Render();

    private void Render()
    {
        if (Account is not { } account)
        {
            return;
        }

        NameText.Text = account.Name;
        HandleText.Text = account.Handle;
        ApiKeyNoteText.Text = account.ApiKeyNote;
        if (!copiedReset.IsRunning)
        {
            ShowUserId();
        }
        Avatar.DisplayName = account.Name;
        Avatar.ProfilePicture = account.AvatarUri is { } avatarUri ? new BitmapImage(avatarUri) : null;
        AutomationProperties.SetName(UserIdButton, $"User ID {account.UserIdText}. Copy");
        AutomationProperties.SetName(RemoveButton, $"Remove {account.Name}");

        var quota = QuotaText.Present(account.AudioQuota, DateTimeOffset.Now);
        QuotaLabel.Text = quota.Text;
        QuotaLabel.Opacity = quota.IsLoading ? 0 : 1;
        QuotaLabel.Foreground = BrushFor(quota.Tone);
        QuotaProgress.IsActive = quota.IsLoading;
        QuotaProgress.Visibility = quota.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(QuotaButton, quota.ToolTip);
        AutomationProperties.SetName(QuotaButton, quota.AccessibleName);
        AutomationProperties.SetHelpText(QuotaButton, "Refreshes the audio quota");
    }

    private static Brush BrushFor(QuotaTone tone)
    {
        var resourceKey = tone switch
        {
            QuotaTone.Empty => "SystemFillColorCriticalBrush",
            QuotaTone.Low or QuotaTone.Caution => "SystemFillColorCautionBrush",
            _ => "TextFillColorSecondaryBrush",
        };
        return (Brush)Application.Current.Resources[resourceKey];
    }

    private void ShowUserId() => UserIdText.Text = Account?.UserIdText ?? "";

    private void OnPointerEntered(object sender, PointerRoutedEventArgs args) => RemoveButton.Opacity = 1;

    private void OnPointerExited(object sender, PointerRoutedEventArgs args) => RemoveButton.Opacity = 0;

    private void OnCopyUserIdClick(object sender, RoutedEventArgs args)
    {
        if (Account is not { } account)
        {
            return;
        }
        var package = new DataPackage();
        package.SetText(account.UserIdText);
        Clipboard.SetContent(package);

        UserIdText.Text = "Copied";
        copiedReset.Restart();
        Announcer.Announce(this, "Copied");
    }

    private void OnQuotaClick(object sender, RoutedEventArgs args)
    {
        if (Account is { } account)
        {
            account.Actions.RefreshQuota(account);
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs args)
    {
        if (Account is { } account)
        {
            account.Actions.Remove(account);
        }
    }
}
