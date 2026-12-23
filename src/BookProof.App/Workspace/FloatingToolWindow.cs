using Avalonia.Interactivity;

namespace Vipl.BookProof.App.Workspace;

/// <summary>A tool pane's own window: the themed pane header above the pane content, which it releases intact for redocking.</summary>
public sealed class FloatingToolWindow : Window, IFloatingTool
{
    private readonly Window _owner;
    private readonly DockPanel _panel = new();

    internal FloatingToolWindow( Window owner, string title, Control header, Control content )
    {
        _owner = owner;
        Title = UiText.Format( UiText.BookProof, title );
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // A tool window belongs to the workspace that owns it: it stays with that window instead of adding its own taskbar entry.
        ShowInTaskbar = false;
        Classes.AddRange( [ "studio", StudioClasses.FloatingToolWindow ] );
        var chrome = new Border
        {
            Child = header,
            Classes = { StudioClasses.Source, StudioClasses.FloatingToolHeader }
        };
        DockPanel.SetDock( chrome, Dock.Top );
        _panel.Children.Add( chrome );
        _panel.Children.Add( content );
        Content = _panel;
        AddHandler( KeyDownEvent, WaitForDialog, RoutingStrategies.Tunnel );
        AddHandler( TextInputEvent, WaitForDialog, RoutingStrategies.Tunnel );
        AddHandler( PointerPressedEvent, WaitForDialog, RoutingStrategies.Tunnel );
        AddHandler( ContextRequestedEvent, WaitForDialog, RoutingStrategies.Tunnel );
        App.LeaveKeyboardToOwner( this, owner );
    }

    /// <summary>A dialog blocks the workspace window until it is answered. Its floating windows wait too, instead of changing what the dialog asks about (#63).</summary>
    private void WaitForDialog( object? sender, RoutedEventArgs e )
    {
        if ( App.DialogAbove( _owner ) is not { } dialog )
            return;
        e.Handled = true;
        dialog.Activate();
    }

    public void ShowTool() => Show( _owner );

    public FloatingToolBounds CaptureBounds() => FloatingWindowPlacement.Capture( this );

    public void Place( FloatingToolBounds? saved, IReadOnlyList<MonitorWorkArea>? screens = null ) =>
        FloatingWindowPlacement.Place( this, _owner, saved, screens ?? FloatingWindowPlacement.WorkAreas( _owner ) );

    /// <summary>Takes the pane content out of the window so a dock region can show it again.</summary>
    public void Release( Control content )
    {
        _panel.Children.Remove( content );
        Content = null;
    }
}
