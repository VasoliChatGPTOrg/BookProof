using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Selects and shows a panel. A panel the docking registry does not know is a programming error, not a no-op.</summary>
    private async Task FocusToolAsync( string pane )
    {
        if ( !KnownPane( pane ) )
        {
            throw new ArgumentOutOfRangeException( nameof( pane ), pane, null );
        }

        if ( ToolDock?.PaneIds.Contains( pane ) != true )
            return;
        if ( pane == CorrectionPane && State.Mode != WorkMode.Compare )
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshAfterStructureChangeAsync();
        }
        SelectToolPane( pane );
        // Focusing the book panel by its resources command shows the resources; the contents have their own command.
        switch ( pane )
        {
            case BookPane:
                ContentsPanel.ShowBookView( true );
                break;
            case FindPane:
                EnsureFindPaneSpace();
                _findPanel.FocusQuery();
                break;
            case PdfAlignmentPane:
                EnsurePdfAlignmentSpace();
                break;
            case ValidationPane when _problems.HasAccessibilityFindings:
                EnsureBottomToolSpace( pane, "Panel.AuditProblemsMinimumHeight" );
                break;
            default:
                EnsureModulePaneSpace( pane );
                break;
        }

        GlobalStatus.Text = UiText.Format( UiText.Opened, ToolTitle( pane ) );
    }
}
