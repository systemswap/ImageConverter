using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ImageConverter.Ai;

public partial class BackgroundPanel : UserControl
{
    public BackgroundPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Scrolls the list of colours to the chosen one: with many colours a new one lies outside the visible part. Only the
    /// list scrolls – <c>BringIntoView</c> would move the whole tab under the pointer as well.
    /// </summary>
    private void OnWandRowChosen(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true, Parent.Parent: Control row }) return;
        Dispatcher.UIThread.Post(() =>   // a new row has its place only after the layout
        {
            if (row.TranslatePoint(default, WandList) is not { } at) return;
            var below = at.Y + row.Bounds.Height - WandList.Viewport.Height;
            if (at.Y < 0) WandList.Offset += new Vector(0, at.Y);
            else if (below > 0) WandList.Offset += new Vector(0, below);
        }, DispatcherPriority.Loaded);
    }
}
