namespace Vipl.BookProof.App.Workspace;

/// <summary>A tool pane's own window: the themed pane header above the pane content, which it releases intact for redocking.</summary>
internal sealed class FloatingToolWindow : Window
{
    private readonly DockPanel _panel = new();

    internal FloatingToolWindow( string title, Control header, Control content )
    {
        Title = UiText.Format( UiText.BookProof, title );
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // A tool window belongs to the workspace that owns it: it stays with that window instead of adding its own taskbar entry.
        ShowInTaskbar = false;
        Classes.AddRange( [ "studio", "studio-floating-tool-window" ] );
        var chrome = new Border
        {
            Child = header,
            Classes = { "studio-source", "studio-floating-tool-header" }
        };
        DockPanel.SetDock( chrome, Avalonia.Controls.Dock.Top );
        _panel.Children.Add( chrome );
        _panel.Children.Add( content );
        Content = _panel;
    }

    /// <summary>Takes the pane content out of the window so a dock region can show it again.</summary>
    internal void Release( Control content )
    {
        _panel.Children.Remove( content );
        Content = null;
    }
}
