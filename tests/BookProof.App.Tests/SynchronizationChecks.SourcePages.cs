using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    private const string SourcePageNavigation = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body>"
        + "<nav epub:type='toc' id='contents'><ol><li><a href='book.xhtml'>Opening</a></li><li><a href='second.xhtml'>Closing</a></li></ol></nav>"
        + "<nav epub:type='page-list'><ol><li><a href='book.xhtml#pv'>v</a></li><li><a href='book.xhtml#p1'>1</a></li><li><a href='second.xhtml#p1b'>1</a></li><li><a href='second.xhtml#lost'>9</a></li></ol></nav></body></html>";

    // #435 and #655. The Reading provider must preserve page markers, duplicate labels, boundaries and draft positions.
    [ AvaloniaFact( DisplayName = "Source page commands follow the page list across documents, name repeated labels, stop at the ends, go to a chosen page and say when a book has none" ) ]
    public void SourcePageNavigationChecks()
    {
        var book = TwoChapterBook( "<h1>Opening</h1><p>Before <span id='pv' epub:type='pagebreak' role='doc-pagebreak' aria-label='v'></span>middle <span id='p1' epub:type='pagebreak' role='doc-pagebreak' aria-label='1'></span>after</p>",
            "<h1>Closing</h1><p>Two <span id='p1b' epub:type='pagebreak' role='doc-pagebreak' aria-label='1'></span>end</p>" );
        Pump( book.ReplaceDocumentSourceAsync( "nav.xhtml", SourcePageNavigation ) );
        var ( studio, draft, baseline ) = OpenWithDraft( book, "Before", "x" );

        Assert.True( studio.SearchCommandsFor( "source-page-go" ).Any() && studio.CommandUnavailable( "source-page-next" ) is null, "The source page commands are not registered" );
        Move( "source-page-next", "book.xhtml", "pv", "v", 1 );
        Move( "source-page-next", "book.xhtml", "p1", "1", 2 );
        Assert.True( studio.GlobalStatus.Text!.EndsWith( UiText.Format( ReadingText.SourcePageLabelShared, 2, "1" ), StringComparison.Ordinal ), "A repeated label is not named: " + studio.GlobalStatus.Text );
        Move( "source-page-next", "second.xhtml", "p1b", "1", 3 );
        NavigateTo( studio, "source-page-next", "second.xhtml", "p1b", ReadingText.NoNextSourcePage, stays: true );
        Move( "source-page-previous", "book.xhtml", "p1", "1", 2 );
        Move( "source-page-previous", "book.xhtml", "pv", "v", 1 );
        NavigateTo( studio, "source-page-previous", "book.xhtml", "pv", ReadingText.NoPreviousSourcePage, stays: true );

        // Going to a page by its label offers the book's own pages; a cancelled choice stays where it was.
        SourcePageRequest? asked = null;
        studio.DialogAnswers.SourcePage = request =>
        {
            asked = request;
            return Task.FromResult<int?>( null );
        };
        Execute( studio, "source-page-go" );
        Assert.True( asked is { Set.Origin: SourcePageOrigin.PageList, Set.Unresolved: 1, Current: 0 } && asked.Set.Pages.Select( page => page.Label ).SequenceEqual( [ "v", "1", "1" ] ) && ReadingElement( studio ) == ( "book.xhtml", "pv" ),
            $"The page choice was not asked with the book's pages: {asked?.Set.Origin} {asked?.Current}" );
        studio.DialogAnswers.SourcePage = _ => Task.FromResult<int?>( 2 );
        Move( "source-page-go", "second.xhtml", "p1b", "1", 3 );
        Assert.True( DraftAndBookKept( studio, draft, baseline ), "Source page navigation changed a draft or the book" );
        studio.CloseTestSession();

        // The dialog narrows by label and prefers the exact label after the reading place.
        var owner = OpenStudio();
        var set = SourcePages.Read( book );
        var dialog = TrackView( new SourcePageDialog( new( set, 1 ) ) );
        dialog.Show( owner );
        var label = Find<TextBox>( dialog, "SourcePageLabel" );
        var list = Find<ListBox>( dialog, "SourcePageList" );
        var go = Find<Button>( dialog, "SourcePageGo" );
        Assert.True( list.ItemCount == 3 && Selected() == 1 && go.IsEnabled && Find<TextBlock>( dialog, "SourcePageNote" ).Text!.EndsWith( UiText.Format( ReadingText.SourcePagesUnresolved, 1 ), StringComparison.Ordinal ),
            "The dialog does not open on the current page with the unresolved entries named" );
        label.Text = "1";
        Assert.True( list.ItemCount == 2 && Selected() == 2, "An exact label does not select the page after the reading place" );
        label.Text = "V";
        Assert.True( list.ItemCount == 1 && Selected() == 0, "Labels are not matched without regard to case" );
        label.Text = "77";
        Assert.True( list.ItemCount == 0 && !go.IsEnabled, "A label no page has can be confirmed" );
        dialog.Close();
        owner.CloseTestSession();

        // A book without a page list or markers says so and stays in place.
        var plain = OpenRevision( TwoChapterBook( "<h1>Opening</h1><p>Text</p>", "<h1>Closing</h1>" ) );
        var active = plain.State.ActivePath;
        Execute( plain, "source-page-next" );
        Assert.True( plain.GlobalStatus.Text == ReadingText.NoSourcePages && plain.State.ActivePath == active, "A book without source pages did not say so: " + plain.GlobalStatus.Text );
        plain.CloseTestSession();
        return;

        void Move( string command, string path, string id, string pageLabel, int place ) => NavigateTo( studio, command, path, id, UiText.Format( ReadingText.SourcePagePlace, pageLabel, place, 3 ) );

        int? Selected() => ( list.SelectedItem as ListBoxItem )?.Tag as int?;
    }
}
