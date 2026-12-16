using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignInkController InkInput => field ??= new( () => Session, ShowActiveInkTool, message => GlobalStatus.Text = message );

    internal InkMode? ActiveInkMode => InkInput.ActiveInkMode;

    internal bool DrawInk( DesignTextBlock block, IReadOnlyList<InkPoint> points ) => InkInput.DrawInk( block, points );

    private static readonly ( InkMode Mode, string Command )[] InkCommands = [ ( InkMode.Pen, "ink-pen" ), ( InkMode.Pencil, "ink-pencil" ), ( InkMode.Marker, "ink-marker" ), ( InkMode.Eraser, "ink-eraser" ) ];

    private void RegisterInkCommands()
    {
        foreach ( var ( mode, command ) in InkCommands )
        {
            _commandRouter.Register( command, () => InkInput.ToggleInkMode( mode ), DesignViewUnavailable );
        }
    }

    /// <summary>The ink tools as a row of icon buttons for the Annotations panel; the active tool is shown pressed.</summary>
    private StackPanel InkToolControls()
    {
        var tools = ContentCommandControls( InkCommands.Select( entry => entry.Command ) );
        ShowActiveInkTool();
        return tools;
    }

    private void ShowActiveInkTool()
    {
        foreach ( var ( candidate, command ) in InkCommands )
        {
            foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
            {
                control.Classes.Set( StudioClasses.PanelShown, ActiveInkMode == candidate );
            }
        }
    }
}
