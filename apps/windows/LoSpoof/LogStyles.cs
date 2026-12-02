using LoSpoof.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace LoSpoof;

public static class LogStyles
{
    public static Brush LevelBrush(LogLevel level)
    {
        var resourceKey = level switch
        {
            LogLevel.Success => "SystemFillColorSuccessBrush",
            LogLevel.Warning => "SystemFillColorCautionBrush",
            LogLevel.Error => "SystemFillColorCriticalBrush",
            _ => "TextFillColorSecondaryBrush",
        };
        return (Brush)Application.Current.Resources[resourceKey];
    }
}
