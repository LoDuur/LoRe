using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace LoSpoof;

public sealed partial class ResizeHandle : Grid
{
    public ResizeHandle()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeNorthSouth);
    }
}
