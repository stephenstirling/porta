using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Porta;

/// <summary>A Grid that shows the hand pointer while the mouse is over it, like a link. (WinUI only lets an element set its own cursor.)</summary>
public sealed partial class HandCursorGrid : Grid
{
    public HandCursorGrid() => ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
}
