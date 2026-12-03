namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Action? _balanceSourceColumns;

    private Grid ComparisonColumns( IReadOnlyList<Control> panes )
    {
        string[] names = panes.Count == 3 ? [ UiText.PDF, SideCaption( BookSide.Original ), SideCaption( BookSide.Revision ) ] : [ SideCaption( BookSide.Original ), SideCaption( BookSide.Revision ) ];
        var layout = new SourceColumnLayout( panes,
            State.SourcePaneWeights( panes.Count ),
            names,
            weights =>
        {
            if ( panes.Count == 3 )
            {
                State.ThreeWayPaneWeights = [ .. weights ];
            }
            else
            {
                State.TwoWayPaneWeights = [ .. weights ];
            }
        },
            // With a scan the first pane is the PDF; uniform typography applies only where two text panes meet.
            before => DividerSyncControl( panes.Count < 3 || before > 0 ) );
        _balanceSourceColumns = panes.Count > 1 ? layout.Balance : null;
        Views.Register( () =>
        {
            layout.Dispose();
            _balanceSourceColumns = null;
            _dividerSyncControls.Clear();
        } );
        return layout.Grid;
    }

    private Grid? ActiveSourceColumns => EditorHost.Content is Grid grid && grid.Classes.Contains( "studio-source-columns" ) && grid.ColumnDefinitions.Count > 1 ? grid : null;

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
