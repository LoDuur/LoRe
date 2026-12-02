using System.ComponentModel;
using System.Runtime.CompilerServices;
using LoSpoof.Core;

namespace LoSpoof;

public sealed class AccountItem : INotifyPropertyChanged
{
    private AccountSummary summary;
    private Uri? avatarUri;

    public AccountItem(AccountSummary summary, AccountActions actions)
    {
        this.summary = summary;
        Actions = actions;
        _ = LoadAvatarAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AccountActions Actions { get; }

    public long UserId => summary.UserId;

    public string Name => summary.Name;

    public string Handle => $"@{summary.Username} · ";

    public string UserIdText => summary.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string ApiKeyNote => summary.HasApiKey ? "" : " · no API key";

    public bool IsActive => summary.IsActive;

    public AudioQuotaStatus? AudioQuota => summary.AudioQuota;

    public Uri? AvatarUri
    {
        get => avatarUri;
        private set => SetField(ref avatarUri, value);
    }

    public void Update(AccountSummary newSummary)
    {
        if (newSummary == summary)
        {
            return;
        }
        summary = newSummary;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    public override string ToString() => Name;

    private async Task LoadAvatarAsync() => AvatarUri = await AvatarLookup.HeadshotUriAsync(summary.UserId);

    private void SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed record AccountActions(Action<AccountItem> Remove, Action<AccountItem> RefreshQuota);
