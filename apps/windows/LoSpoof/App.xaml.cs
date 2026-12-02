using Microsoft.UI.Xaml;

namespace LoSpoof;

public partial class App : Application
{
    private MainWindow? mainWindow;

    public App()
    {
        InitializeComponent();
    }

    public void BringToFront() => mainWindow?.DispatcherQueue.TryEnqueue(() => mainWindow.BringToFront());

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        mainWindow = new MainWindow();
        mainWindow.Activate();
    }
}
