namespace Vipl.BookProof.Formatting;

public sealed class TextTransformDialog : DialogView
{
    public TextTransformDialog( string title, IReadOnlyList<ViewChoice<SourceCleanupPreview>> previews, bool selectOccurrences = false )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        var choice = new ComboBox
        {
            ItemsSource = previews,
            SelectedIndex = 0
        };
        Describe( choice, title );
        var changes = new ListBox
        {
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" ),
            SelectionMode = selectOccurrences ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single
        };
        var summary = Announced( Text( string.Empty ) );
        var apply = Forms.PrimaryButton( ControlsText.Apply,
            () => selectOccurrences
            ? Selected().SelectChanges( changes.SelectedItems!.OfType<ViewChoice<int>>().Select( row => row.Value ).ToHashSet() )
            : Selected() );
        if ( selectOccurrences )
        {
            Describe( changes, ControlsText.ChooseTextOccurrences );
            changes.SelectionChanged += ( _, _ ) => apply.IsEnabled = changes.SelectedItems!.Count > 0;
        }
        Content = Forms.ScrollingForm( [ DialogTitle( title ) ], apply, new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children = { choice, summary, changes }
        } );
        choice.SelectionChanged += ( _, _ ) => Refresh();
        Refresh();
        return;

        SourceCleanupPreview Selected() => ( ( ViewChoice<SourceCleanupPreview> ) choice.SelectedItem! ).Value;

        void Refresh()
        {
            var preview = Selected();
            summary.Text = ControlsText.Format( ControlsText.TypographyProposedCount, preview.Changes.Count );
            apply.IsEnabled = preview.Changes.Count > 0;
            changes.ItemsSource = preview.Changes.Select( change => new ViewChoice<int>( change.Start,
                ControlsText.Format( ControlsText.CleanupChangeRow, change.Start, change.Description, change.Before, change.After ) ) ).ToArray();
            if ( selectOccurrences )
            {
                changes.SelectAll();
            }
        }
    }
}
