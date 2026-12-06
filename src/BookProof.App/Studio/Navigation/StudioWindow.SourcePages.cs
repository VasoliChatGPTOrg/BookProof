namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NextSourcePageCommand = "source-page-next";
    private const string PreviousSourcePageCommand = "source-page-previous";
    private const string GoToSourcePageCommand = "source-page-go";

    /// <summary>The page last gone to and the reading offset seen right after; it stands for the place until the reader moves.</summary>
    private sealed record ReachedSourcePage( BookSide Side, SourcePage Page, int? Seen );

    private ReachedSourcePage? _reachedSourcePage;

    /// <summary>The source pages of the book being read, from its page list and page markers, with drafts previewed.</summary>
    private SourcePageSet? ReadSourcePages()
    {
        if ( ActiveBuffer is not { } buffer || Session.BookFor( buffer.Side ) is not { } book )
            return null;
        return SourcePages.Read( book, path => Session.FindBuffer( buffer.Side, path )?.ValidPreview ?? book.GetDocumentSource( path ) );
    }

    /// <summary>
    /// The pages to navigate by, or null after saying why there are none. The book is read when a command runs, not
    /// when its availability is asked, so a large book does not slow every command query.
    /// </summary>
    private SourcePageSet? NavigableSourcePages()
    {
        if ( ReadSourcePages() is { Pages.IsEmpty: false } set )
            return set;
        GlobalStatus.Text = UiText.NoSourcePages;
        return null;
    }

    /// <summary>
    /// Where the reader is among the documents of the book: the page just gone to while the reading place has not moved,
    /// otherwise the caret or the reading position. A resource outside the reading order stands before every page.
    /// </summary>
    private ( int Document, int Offset ) SourcePagePlace( Book book, SourceBuffer buffer )
    {
        var document = book.Documents.Select( item => item.Path ).ToList().IndexOf( buffer.Path );
        var offset = ReadingPlace()?.Offset ?? 0;
        if ( _reachedSourcePage is { } reached && reached.Side == buffer.Side && reached.Page.Path == buffer.Path && reached.Seen == offset )
            return ( reached.Page.Document, reached.Page.Offset );
        return ( document, document < 0 ? - 1 : offset );
    }

    private async Task MoveToSourcePageAsync( bool forward )
    {
        if ( ActiveBuffer is not { } buffer || Session.BookFor( buffer.Side ) is not { } book || NavigableSourcePages() is not { } set )
            return;
        var ( document, offset ) = SourcePagePlace( book, buffer );
        var target = SourcePages.Neighbour( set.Pages, document, offset, forward );
        if ( target < 0 )
        {
            GlobalStatus.Text = forward ? UiText.NoNextSourcePage : UiText.NoPreviousSourcePage;
            return;
        }
        await GoToSourcePageAsync( buffer.Side, set, target ).ConfigureAwait(false);
    }

    /// <summary>Asks for a page by its label among the book's own pages and goes to the chosen one.</summary>
    private async Task ChooseSourcePageAsync()
    {
        if ( ActiveBuffer is not { } buffer || Session.BookFor( buffer.Side ) is not { } book || NavigableSourcePages() is not { } set )
            return;
        var session = Session;
        var ( document, offset ) = SourcePagePlace( book, buffer );
        if ( await Dialogs.SourcePageAsync( this, new( set, SourcePages.Current( set.Pages, document, offset ) ) ).ConfigureAwait(false) is not { } chosen )
            return;
        // The book may have changed while the dialog was open; a page that is no longer there is not guessed at.
        if ( _closed || !ReferenceEquals( session, Session ) || ReadSourcePages() is not { } current || chosen < 0 || chosen >= current.Pages.Length || current.Pages[ chosen ] != set.Pages[ chosen ] )
        {
            GlobalStatus.Text = UiText.SourcePagesChanged;
            return;
        }
        await GoToSourcePageAsync( buffer.Side, current, chosen ).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the page's document at the page's start and reports the label, the place among the pages and how many
    /// pages share the label. Nothing is edited.
    /// </summary>
    private async Task GoToSourcePageAsync( BookSide side, SourcePageSet set, int index )
    {
        var page = set.Pages[ index ];
        await OpenExplorerLocationAsync( new DocumentLocation( side, page.Path, page.ElementId )
        {
            SourceOffset = page.Offset
        } ).ConfigureAwait(false);
        _reachedSourcePage = new( side, page, ReadingPlace()?.Offset );
        var place = UiText.Format( UiText.SourcePagePlace, page.Label, index + 1, set.Pages.Length );
        var same = SourcePages.Find( set.Pages, page.Label ).Length;
        GlobalStatus.Text = same > 1 ? UiText.Format( UiText.TwoPartDetail, place, UiText.Format( UiText.SourcePageLabelShared, same, page.Label ) ) : place;
    }

    private void RegisterSourcePages()
    {
        _commandRouter.Register( NextSourcePageCommand, () => MoveToSourcePageAsync( true ), BookViewUnavailable );
        _commandRouter.Register( PreviousSourcePageCommand, () => MoveToSourcePageAsync( false ), BookViewUnavailable );
        _commandRouter.Register( GoToSourcePageCommand, ChooseSourcePageAsync, BookViewUnavailable );
    }
}
