using static Vipl.BookProof.Core.WorkspaceDockingState;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string FocusPanelPrefix = "focus-";

    /// <summary>
    /// Registers each catalog focus command by its own identifier, so the router, its startup verification and the command
    /// matrix see one handler per command and an identifier that names no catalog focus command has no handler (TD-79,
    /// proposed in #527). Each identifier is the prefix and the stable panel identity that saved workspaces store.
    /// </summary>
    private void RegisterPanelFocusCommands() => _commandRouter.Register(
        [ "focus-changes", "focus-book", "focus-inspector", "focus-correction", "focus-validation", "focus-find", "focus-pdf-alignment" ],
        id => FocusToolAsync( id[ FocusPanelPrefix.Length .. ] ) );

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
                ShowBookView( true );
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
        }

        GlobalStatus.Text = UiText.Format( UiText.Opened, ToolTitle( pane ) );
    }
}
