using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App;

// #598 (per-change staged selection), owner decision of 2026-12-10: the dry run lists every change its text, CSS and HTML stages
// propose. A checked change is written; unchecking rejects it, the Automation module runs the plan again so each later stage
// reads the text the accepted changes leave, and the reconsidered run becomes the shown one that Apply writes.
public sealed partial class StudioWindow
{
    private ListBox? _automationChanges;
    private TextBlock? _automationNoLongerProposed;
    private AutomationPreview? _automationChangesShown;
    private readonly SuppressionScope _showingAutomationChanges = new();

    private ( Control Heading, ListBox Changes, TextBlock NoLongerProposed ) AutomationChangeControls()
    {
        _automationChanges = RegisterControl( _names,
            "StudioAutomationChanges",
            new ListBox
            {
                SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
                ItemTemplate = new FuncDataTemplate<ViewChoice<AutomationChange>?>( ( option, _ ) => new TextBlock
                {
                    Text = option?.Caption ?? "",
                    TextWrapping = TextWrapping.Wrap
                } )
            } );
        Describe( _automationChanges, UiText.AutomationChangesHeading );
        _automationChanges.SelectionChanged += ( _, _ ) => Events.Start( ChooseAutomationChangeAsync );
        _automationNoLongerProposed = RegisterControl( _names, "StudioAutomationNoLongerProposed", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        return ( Heading( UiText.AutomationChangesHeading ), _automationChanges, _automationNoLongerProposed );
    }

    /// <summary>Lists the shown run's changes, checking those it writes, and what it no longer proposes after a rejection.</summary>
    private void ShowAutomationChanges( AutomationPreview? preview )
    {
        if ( _automationChanges is null || _automationNoLongerProposed is null || ReferenceEquals( preview, _automationChangesShown ) )
            return;
        _automationChangesShown = preview;
        using ( _showingAutomationChanges.Enter() )
        {
            ViewChoice<AutomationChange>[] rows = [ .. preview?.Changes.Select( change => new ViewChoice<AutomationChange>( change, AutomationChangeRow( preview, change ) ) ) ?? [] ];
            _automationChanges.ItemsSource = rows;
            _automationChanges.SelectedItems!.Clear();
            foreach ( var row in rows.Where( row => preview!.Writes( row.Value ) ) )
            {
                _automationChanges.SelectedItems.Add( row );
            }
        }

        _automationNoLongerProposed.Text = preview?.NoLongerProposed is { IsEmpty: false } gone
            ? UiText.Format( UiText.AutomationChangesNoLongerProposed, string.Join( UiText.AutomationChangeSeparator, gone.Select( change => AutomationChangeRow( preview, change ) ) ) )
            : "";
        _automationNoLongerProposed.IsVisible = _automationNoLongerProposed.Text.Length > 0;
        ShowAutomationFiles( preview );
    }

    /// <summary>Lists the documents the shown run changes and chooses the first for the comparison.</summary>
    private void ShowAutomationFiles( AutomationPreview? preview )
    {
        _automationFiles!.ItemsSource = preview?.Files.Select( ( file, index ) => new ViewChoice<int>( index, file.Path ) ).ToArray() ?? [];
        _automationFiles.SelectedIndex = preview?.Files.IsEmpty == false ? 0 : - 1;
    }

    private static string AutomationChangeRow( AutomationPreview preview, AutomationChange change )
    {
        var row = UiText.Format( UiText.AutomationChangeRow, change.Stage, preview.Stages[ change.Stage - 1 ].Name, change.Path, change.Before, change.After );
        return preview.New.Contains( change ) ? UiText.Format( UiText.AutomationChangeNew, row )
            : preview.LeftOut.Contains( change ) && !preview.Rejected.Contains( change ) ? UiText.Format( UiText.AutomationChangeBuildsOnRejected, row )
            : row;
    }

    /// <summary>Rejects the change the reviewer unchecked, or accepts again the one checked, and shows the reconsidered run.</summary>
    private async Task ChooseAutomationChangeAsync()
    {
        if ( _showingAutomationChanges.Suppressed || _automationChanges?.SelectedItems is not { } selected || Automation is not { } automation
            || ShownAutomationPreview is not { } preview )
            return;
        var chosen = selected.OfType<ViewChoice<AutomationChange>>().Select( row => row.Value ).ToHashSet();
        if ( preview.Changes.FirstOrDefault( change => chosen.Contains( change ) != preview.Writes( change ) ) is not { } toggled )
            return;
        if ( await automation.ChooseChangeAsync( toggled, chosen.Contains( toggled ) ) is not { } reconsidered || !ReferenceEquals( automation, Automation ) )
            return;
        ShowAutomationOutcome( UiText.Format( UiText.AutomationChangesReconsidered, reconsidered.Changes.Count( reconsidered.Writes ), reconsidered.Rejected.Count,
            reconsidered.NoLongerProposed.Length ) );
    }
}
