using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Reading;

/// <summary>The source pages of the book being read and the page the reading place is on, or -1 before the first page.</summary>
public sealed record SourcePageRequest( SourcePageSet Set, int Current );

/// <summary>
/// Chooses a source page by its label. Typing narrows the list to the labels that contain the text; a label that
/// several pages share lists each of them with its document, so the choice is always one exact page.
/// </summary>
public sealed class SourcePageDialog : DialogView
{
    public SourcePageDialog( SourcePageRequest request )
    {
        Title = ReadingText.GoToSourcePage;
        Classes.Add( StudioClasses.StyleReplacementDialog );
        var pages = request.Set.Pages;
        var label = Forms.TextField( "SourcePageLabel", "", ReadingText.SourcePageLabel );
        label.PlaceholderText = ReadingText.SourcePageLabel;
        var list = Forms.Register( "SourcePageList", new ListBox(), ReadingText.SourcePages );
        var go = Forms.PrimaryButton( ReadingText.GoToSourcePage, () => ( list.SelectedItem as ListBoxItem )?.Tag );
        Forms.Register( "SourcePageGo", go );

        label.WhenTextChanges( ShowMatchingPages );
        list.SelectionChanged += ( _, _ ) => go.IsEnabled = list.SelectedItem is not null;
        list.DoubleTapped += ( _, _ ) =>
        {
            if ( list.SelectedItem is ListBoxItem { Tag: int index } )
            {
                Close( index );
            }
        };
        var origin = request.Set.Origin == SourcePageOrigin.PageList ? ReadingText.SourcePagesFromPageList : ReadingText.SourcePagesFromMarkers;
        var note = request.Set.Unresolved > 0 ? ControlsText.Format( ControlsText.TwoPartDetail, origin, ControlsText.Format( ReadingText.SourcePagesUnresolved, request.Set.Unresolved ) ) : origin;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), Forms.Register( "SourcePageNote", WrappedText( note ) ) ],
            go,
            FormFields( Text( ReadingText.SourcePageLabel ), label, list ) );
        ShowMatchingPages();
        Opened += ( _, _ ) => label.Focus();
        return;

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
                    Content = ControlsText.Format( ControlsText.TwoPartDetail, pages[ index ].Label, pages[ index ].Path )
                } );
            }

            // An exact label wins over one that only contains the text; among equal labels the first after the reading place.
            var rows = list.Items.OfType<ListBoxItem>().ToArray();
            var exact = rows.Where( row => string.Equals( pages[ ( int ) row.Tag! ].Label, wanted, StringComparison.OrdinalIgnoreCase ) ).ToArray();
            list.SelectedItem = exact.FirstOrDefault( row => ( int ) row.Tag! > request.Current ) ?? exact.FirstOrDefault()
                ?? ( wanted.Length == 0 ? rows.FirstOrDefault( row => ( int ) row.Tag! == request.Current ) : rows.FirstOrDefault() );
            go.IsEnabled = list.SelectedItem is not null;
        }
    }
}
