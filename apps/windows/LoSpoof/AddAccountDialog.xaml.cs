using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace LoSpoof;

public sealed partial class AddAccountDialog : ContentDialog
{
    private static readonly Uri LoginUri = new("https://www.roblox.com/login");
    private const string SessionCookieName = ".ROBLOSECURITY";
    private const string RobloxCookieUrl = "https://www.roblox.com";

    private readonly EngineController engine;
    private string capturedCookie = "";
    private bool isLoginBrowserReady;

    internal AddAccountDialog(EngineController engine)
    {
        this.engine = engine;
        InitializeComponent();
        Opened += async (_, _) => await StartLoginBrowserAsync();
        Closed += OnClosed;
    }

    private bool IsSignInSelected => MethodPicker.SelectedIndex == 0;

    private string EnteredCookie => (IsSignInSelected ? capturedCookie : CookieBox.Password).Trim();

    private async Task StartLoginBrowserAsync()
    {
        if (isLoginBrowserReady)
        {
            return;
        }

        try
        {
            var environment = await CoreWebView2Environment.CreateWithOptionsAsync(
                null,
                AppPaths.LoginBrowserDirectory,
                new CoreWebView2EnvironmentOptions());
            await LoginWebView.EnsureCoreWebView2Async(environment);
            LoginWebView.CoreWebView2.CookieManager.DeleteAllCookies();
            LoginWebView.CoreWebView2.NavigationCompleted += async (_, _) => await CaptureSessionCookieAsync();
            LoginWebView.Source = LoginUri;
            isLoginBrowserReady = true;
        }
        catch (Exception error)
        {
            ShowError($"Couldn't open the Roblox sign-in page ({error.Message}). Use the Cookie option instead.");
        }
    }

    private async Task CaptureSessionCookieAsync()
    {
        if (capturedCookie.Length > 0 || LoginWebView.CoreWebView2 is not { } browser)
        {
            return;
        }

        var cookies = await browser.CookieManager.GetCookiesAsync(RobloxCookieUrl);
        var sessionCookie = cookies.FirstOrDefault(cookie => cookie.Name == SessionCookieName && cookie.Value.Length > 0);
        if (sessionCookie is null)
        {
            return;
        }

        capturedCookie = sessionCookie.Value;
        browser.CookieManager.DeleteAllCookies();
        LoginWebView.Visibility = Visibility.Collapsed;
        SignedInInfoBar.IsOpen = true;
        UpdatePrimaryButton();
    }

    private void OnMethodChanged(object sender, SelectionChangedEventArgs args)
    {
        if (SignInPanel is null)
        {
            return;
        }
        SignInPanel.Visibility = IsSignInSelected ? Visibility.Visible : Visibility.Collapsed;
        CookieBox.Visibility = IsSignInSelected ? Visibility.Collapsed : Visibility.Visible;
        ErrorInfoBar.IsOpen = false;
        UpdatePrimaryButton();
    }

    private void OnCredentialChanged(object sender, RoutedEventArgs args) => UpdatePrimaryButton();

    private void UpdatePrimaryButton() => IsPrimaryButtonEnabled = EnteredCookie.Length > 0;

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var deferral = args.GetDeferral();
        IsPrimaryButtonEnabled = false;
        ErrorInfoBar.IsOpen = false;
        try
        {
            await engine.AddAccountAsync(EnteredCookie, ApiKeyBox.Password.Trim());
        }
        catch (Exception error)
        {
            args.Cancel = true;
            ShowError(error.Message);
        }
        finally
        {
            UpdatePrimaryButton();
            deferral.Complete();
        }
    }

    private void ShowError(string message)
    {
        ErrorInfoBar.Message = message;
        ErrorInfoBar.IsOpen = true;
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        if (LoginWebView.CoreWebView2 is { } browser)
        {
            browser.CookieManager.DeleteAllCookies();
        }
        LoginWebView.Close();
    }
}
