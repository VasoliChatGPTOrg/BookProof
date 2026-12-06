namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class TextTransformDialog : StudioDialog
{
    internal TextTransformDialog( string title, IReadOnlyList<ViewChoice<SourceCleanupPreview>> previews, bool selectOccurrences = false )
    {
        Title = title;
        Classes.Add( "studio-presentation-dialog" );
        var choice = new ComboBox
        {
            ItemsSource = previews,
            SelectedIndex = 0
        };
        StudioControls.Describe( choice, title );
        var changes = new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" ),
            SelectionMode = selectOccurrences ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single
        };
        var summary = StudioControls.Text( string.Empty );
        var apply = PrimaryButton( UiText.Apply,
            () => selectOccurrences
            ? Selected().SelectChanges( changes.SelectedItems!.OfType<ViewChoice<int>>().Select( row => row.Value ).ToHashSet() )
            : Selected() );
        if ( selectOccurrences )
        {
            StudioControls.Describe( changes, UiText.ChooseTextOccurrences );
            changes.SelectionChanged += ( _, _ ) => apply.IsEnabled = changes.SelectedItems!.Count > 0;
        }
        Content = ScrollingForm( [ DialogTitle( title ) ], apply, new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children = { choice, summary, changes }
        } );
        choice.SelectionChanged += ( _, _ ) => Refresh();
        Refresh();
        return;

        SourceCleanupPreview Selected() => ( ( ViewChoice<SourceCleanupPreview> ) choice.SelectedItem! ).Value;

        void Refresh()
        {
            var preview = Selected();
            summary.Text = UiText.Format( UiText.TypographyProposedCount, preview.Changes.Count );
            apply.IsEnabled = preview.Changes.Count > 0;
            changes.ItemsSource = preview.Changes.Select( change => new ViewChoice<int>( change.Start,
                UiText.Format( UiText.CleanupChangeRow, change.Start, change.Description, change.Before, change.After ) ) ).ToArray();
            if ( selectOccurrences )
            {
                changes.SelectAll();
            }
        }
    }
}
