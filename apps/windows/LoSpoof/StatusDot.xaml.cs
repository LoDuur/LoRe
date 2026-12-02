using LoSpoof.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace LoSpoof;

public sealed partial class StatusDot : UserControl
{
    private static readonly UISettings SystemUISettings = new();

    private LogActivity? currentActivity;

    public StatusDot()
    {
        InitializeComponent();
        SetActivity(LogActivity.Idle);
    }

    public void SetActivity(LogActivity activity)
    {
        if (currentActivity == activity)
        {
            return;
        }
        currentActivity = activity;

        var resourceKey = activity switch
        {
            LogActivity.Busy => "SystemFillColorCautionBrush",
            LogActivity.Error => "SystemFillColorCriticalBrush",
            LogActivity.Done => "SystemFillColorSuccessBrush",
            _ => "SystemFillColorNeutralBrush",
        };
        Dot.Fill = (Brush)Application.Current.Resources[resourceKey];
        AutomationProperties.SetName(this, activity.ToString());

        if (activity == LogActivity.Busy && SystemUISettings.AnimationsEnabled)
        {
            PulseStoryboard.Begin();
        }
        else
        {
            PulseStoryboard.Stop();
            Dot.Opacity = 1;
        }
    }
}
