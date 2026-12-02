using Microsoft.UI.Xaml;

namespace LoSpoof;

public partial class App : Application
{
    private MainWindow? mainWindow;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => CrashLog.Write(args.Exception);
        if (Environment.GetEnvironmentVariable("LOSPOOF_TRACE_EXCEPTIONS") == "1")
        {
            AppDomain.CurrentDomain.FirstChanceException += (_, args) => CrashLog.Write(args.Exception);
        }
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception error)
            {
                CrashLog.Write(error);
            }
        };
    }

    public void BringToFront() => mainWindow?.DispatcherQueue.TryEnqueue(() => mainWindow.BringToFront());

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            mainWindow = new MainWindow();
            mainWindow.Activate();
        }
        catch (Exception error)
        {
            CrashLog.Write(error);
            throw;
        }
    }
}
