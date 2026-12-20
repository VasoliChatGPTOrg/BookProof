namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Grid? ActiveSourceColumns => EditorHost.Content is Grid grid && grid.Classes.Contains( StudioClasses.Markers.SourceColumns ) && grid.ColumnDefinitions.Count > 1 ? grid : null;

    private void UpdateSourceColumnCommands() =>
        UpdateCommandAvailability( [ "balance-source-columns", "focus-source-divider" ], _ => UiText.ResizeVisibleSourcesHelp );

    private void BalanceSourceColumns()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = ShellText.ShowAtLeastTwoSourceColumnsFirst;
            return;
        }
        Panes.BalanceColumns();
        GlobalStatus.Text = UiText.SourceColumnsBalanced;
    }

    private void FocusSourceDivider()
    {
        if ( ActiveSourceColumns is null )
        {
            GlobalStatus.Text = ShellText.ShowAtLeastTwoSourceColumnsFirst;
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
