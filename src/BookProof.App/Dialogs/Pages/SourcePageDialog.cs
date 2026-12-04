namespace Vipl.BookProof.App.Dialogs;

/// <summary>The source pages of the book being read and the page the reading place is on, or -1 before the first page.</summary>
internal sealed record SourcePageRequest( SourcePageSet Set, int Current );

/// <summary>
/// Chooses a source page by its label. Typing narrows the list to the labels that contain the text; a label that
/// several pages share lists each of them with its document, so the choice is always one exact page.
/// </summary>
internal sealed class SourcePageDialog : StudioDialog
{
    internal SourcePageDialog( SourcePageRequest request )
    {
        Title = UiText.GoToSourcePage;
        Classes.Add( "studio-style-replacement-dialog" );
        var pages = request.Set.Pages;
        var label = TextField( "SourcePageLabel", "", UiText.SourcePageLabel );
        label.PlaceholderText = UiText.SourcePageLabel;
        var list = Register( "SourcePageList", new ListBox(), UiText.SourcePages );
        var go = PrimaryButton( UiText.GoToSourcePage, () => ( list.SelectedItem as ListBoxItem )?.Tag );
        Register( "SourcePageGo", go );

        void ShowMatchingPages()
        {
            var wanted = label.Text?.Trim() ?? "";
            list.Items.Clear();
            for ( var index = 0; index < pages.Length; index ++ )
            {
                if ( wanted.Length > 0 && !pages[ index ].Label.Contains( wanted, StringComparison.OrdinalIgnoreCase ) )
                    continue;
                list.Items.Add( new ListBoxItem
                {
                    Tag = index,
                    Content = UiText.Format( UiText.TwoPartDetail, pages[ index ].Label, pages[ index ].Path )
                } );
            }

            // An exact label wins over one that only contains the text; among equal labels the first after the reading place.
            var rows = list.Items.OfType<ListBoxItem>().ToArray();
            var exact = rows.Where( row => string.Equals( pages[ ( int ) row.Tag! ].Label, wanted, StringComparison.OrdinalIgnoreCase ) ).ToArray();
            list.SelectedItem = exact.FirstOrDefault( row => ( int ) row.Tag! > request.Current ) ?? exact.FirstOrDefault()
                ?? ( wanted.Length == 0 ? rows.FirstOrDefault( row => ( int ) row.Tag! == request.Current ) : rows.FirstOrDefault() );
            go.IsEnabled = list.SelectedItem is not null;
        }

        label.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBox.TextProperty )
            {
                ShowMatchingPages();
            }
        };
        list.SelectionChanged += ( _, _ ) => go.IsEnabled = list.SelectedItem is not null;
        list.DoubleTapped += ( _, _ ) =>
        {
            if ( list.SelectedItem is ListBoxItem { Tag: int index } )
            {
                Close( index );
            }
        };
        var origin = request.Set.Origin == SourcePageOrigin.PageList ? UiText.SourcePagesFromPageList : UiText.SourcePagesFromMarkers;
        var note = request.Set.Unresolved > 0 ? UiText.Format( UiText.TwoPartDetail, origin, UiText.Format( UiText.SourcePagesUnresolved, request.Set.Unresolved ) ) : origin;
        Content = ScrollingForm( [ DialogTitle( Title ), Register( "SourcePageNote", StudioControls.WrappedText( note ) ) ],
            go,
            FormFields( StudioControls.Text( UiText.SourcePageLabel ), label, list ) );
        ShowMatchingPages();
        Opened += ( _, _ ) => label.Focus();
    }
}
