using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DesignInkController InkInput => field ??= new( () => Session, ShowActiveInkTool, message => GlobalStatus.Text = message );

    internal InkMode? ActiveInkMode => InkInput.ActiveInkMode;

    internal bool DrawInk( DesignTextBlock block, IReadOnlyList<InkPoint> points ) => InkInput.DrawInk( block, points );

    private void RegisterInkCommands()
    {
        InkCommands commands = new( InkInput );
        commands.Register( _commandRouter, DesignViewUnavailable );
    }

    /// <summary>The ink tools as a row of icon buttons for the Annotations panel; the active tool is shown pressed.</summary>
    private StackPanel InkToolControls()
    {
        var tools = ContentCommandControls( InkCommands.Definitions.Select( entry => entry.Id ) );
        ShowActiveInkTool();
        return tools;
    }

    private void ShowActiveInkTool()
    {
        var active = InkCommands.Active( ActiveInkMode );
        foreach ( var ( command, _, _ ) in InkCommands.Definitions )
        {
            foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
            {
                control.Classes.Set( StudioClasses.PanelShown, active == command );
            }
        }
    }
}
