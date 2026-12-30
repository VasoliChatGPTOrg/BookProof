using Avalonia.Input;
using Avalonia.Interactivity;
using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignInkController InkInput => field ??= new( () => Session, () => _runtime.InkBrushes.Current, ShowActiveInkTool, message => GlobalStatus.Text = message );

    private InkBrushCommands InkBrush => field ??= new( _runtime.InkBrushes, () => InkInput.DrawingTool, ShowInkBrush, message => GlobalStatus.Text = message );

    internal InkMode? ActiveInkMode => InkInput.ActiveInkMode;

    private void RegisterInkCommands()
    {
        InkCommands commands = new( InkInput );
        commands.Register( _commandRouter, DesignViewUnavailable );
        InkBrush.Register( _commandRouter, ( brushes, tool ) => Dialogs.InkBrushesAsync( this, brushes, tool ), DesignViewUnavailable );
    }

    /// <summary>The ink tools as a row of icon buttons for the Annotations panel; the active tool is shown pressed.</summary>
    private WrapPanel InkToolControls()
    {
        var tools = WrappingRow( ContentCommandControls( InkCommands.Definitions.Select( entry => entry.Id ) ) );
        ShowActiveInkTool();
        return tools;
    }

    /// <summary>Shows the active tool in all its places. A tool also shows the marks, because hidden marks would hide what it draws.</summary>
    private void ShowActiveInkTool()
    {
        var active = InkCommands.Active( ActiveInkMode );
        foreach ( var ( command, _, _ ) in InkCommands.Definitions )
        {
            ShowCommandToggle( command, active == command );
            foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
            {
                control.Classes.Set( StudioClasses.PanelShown, active == command );
            }
        }

        if ( active is null )
            return;
        ShowInkBrush();
        _ = Activity.Track( Reader.ChangeAnnotationDisplayAsync( display => display with
        {
            Shown = true
        } ) );
    }

    private void ShowInkBrush()
    {
        _ribbonChoices.Refresh();
        ReadingControls.ShowReadingToggles();
    }

    /// <summary>Puts the tool away when the marks are hidden.</summary>
    private void HideInkTool()
    {
        if ( !State.AnnotationDisplay.Shown )
        {
            PutInkToolAway();
        }
    }

    /// <summary>Escape puts the tool away before it leaves the clean screen, so the next one leaves it.</summary>
    private void AttachInkKeys() => AddHandler( KeyDownEvent, ( _, e ) => e.Handled = e.Key == Key.Escape && PutInkToolAway(), RoutingStrategies.Tunnel );

    /// <summary>Ends drawing and tells whether a tool was in use.</summary>
    private bool PutInkToolAway()
    {
        if ( ActiveInkMode is not { } mode )
            return false;
        _ = InkInput.ToggleInkMode( mode );
        return true;
    }
}
