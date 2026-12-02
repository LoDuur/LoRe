using Microsoft.UI.Xaml;

namespace LoSpoof;

internal sealed class DispatcherTimerWrapper
{
    private readonly DispatcherTimer timer = new();
    private readonly Action onElapsed;

    public DispatcherTimerWrapper(TimeSpan interval, Action onElapsed)
    {
        this.onElapsed = onElapsed;
        timer.Interval = interval;
        timer.Tick += OnTick;
    }

    public bool IsRunning => timer.IsEnabled;

    public void Restart()
    {
        timer.Stop();
        timer.Start();
    }

    public void Stop() => timer.Stop();

    private void OnTick(object? sender, object args)
    {
        timer.Stop();
        onElapsed();
    }
}
