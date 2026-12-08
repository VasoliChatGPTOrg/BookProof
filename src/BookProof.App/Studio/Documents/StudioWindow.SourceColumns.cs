namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Action? _balanceSourceColumns;

    /// <summary>Whether the second column of the workspace is the print preview rather than a book side.</summary>
    private bool _printPreviewPaneShown;

    private Grid ComparisonColumns( IReadOnlyList<Control> panes )
    {
        string[] names = panes.Count == 3 ? [ UiText.PDF, SideCaption( BookSide.Original ), SideCaption( BookSide.Revision ) ]
            : _printPreviewPaneShown ? [ SideCaption( BookSide.Revision ), UiText.PrintPreviewCaption ]
            : [ SideCaption( BookSide.Original ), SideCaption( BookSide.Revision ) ];
        // The print preview keeps its own widths (#591): resizing it beside the revision leaves the two book sides of Compare as they were.
        var printPreview = _printPreviewPaneShown;
        var layout = new SourceColumnLayout( panes,
            printPreview ? State.PrintPreviewWeights() : State.SourcePaneWeights( panes.Count ),
            names,
            weights =>
        {
            if ( printPreview )
            {
                State.PrintPreviewPaneWeights = [ .. weights ];
            }
            else if ( panes.Count == 3 )
            {
                State.ThreeWayPaneWeights = [ .. weights ];
            }
            else
            {
                State.TwoWayPaneWeights = [ .. weights ];
            }
        },
            // With a scan the first pane is the PDF; uniform typography applies only where two text panes meet.
            // Nor does it apply beside the print preview, which is no text pane.
            before => DividerSyncControl( !_printPreviewPaneShown && ( panes.Count < 3 || before > 0 ) ) );
        _balanceSourceColumns = panes.Count > 1 ? layout.Balance : null;
        Views.Own( layout );
        Views.Register( () =>
        {
            _balanceSourceColumns = null;
            _dividerSyncControls.Clear();
        } );
        return layout.Grid;
    }

    private Grid? ActiveSourceColumns => EditorHost.Content is Grid grid && grid.Classes.Contains( StudioClasses.Markers.SourceColumns ) && grid.ColumnDefinitions.Count > 1 ? grid : null;

    private void UpdateSourceColumnCommands()
    {
        foreach ( var id in new[] { "balance-source-columns", "focus-source-divider" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                var reason = CommandUnavailable( id );
                control.IsEnabled = reason is null;
                ToolTip.SetTip( control, reason ?? UiText.ResizeVisibleSourcesHelp );
            }
        }
    }

    private void BalanceSourceColumns()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = UiText.ShowAtLeastTwoSourceColumnsFirst;
            return;
        }
        _balanceSourceColumns?.Invoke();
        GlobalStatus.Text = UiText.SourceColumnsBalanced;
    }

    private void FocusSourceDivider()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = UiText.ShowAtLeastTwoSourceColumnsFirst;
            return;
        }
        ActiveSourceColumns.Children.OfType<GridSplitter>().FirstOrDefault()?.Focus();
    }

    private void HideInspector()
    {
        State.InspectorHidden = true;
        State.InspectorPinned = false;
        ApplyResponsiveWorkspace();
        GlobalStatus.Text = UiText.InspectorHiddenPanelsOrSearchCommandsCanShowIt;
    }
}
