using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.DocumentNavigation.Tests;

public sealed partial class DocumentNavigationSuite
{
    // #655 and #671. A reader can search across inline markup without mounting an editor for each chapter.
    [ Theory ]
    [ InlineData( BookSide.Original ) ]
    [ InlineData( BookSide.Revision ) ]
    public async Task ReadingSearchPreservesTheSession( BookSide side )
    {
        var session = new EditingSession();
        const string first = "first.xhtml";
        const string second = "second.xhtml";
        var book = await ChapterBook( ( first, "<p>Read <em>this</em>.</p>" ), ( second, "<p>Read this.</p>" ) );
        session.SetBook( side, book );
        var buffers = session.Buffers.ToArray();
        var version = session.ChangeVersion;
        var search = Assert.IsType<RenderedBookSearch>( await RenderedBookSearch.FindAsync( session, side, "Read this", ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( new[] { first, second }, search.Result.Matches.Select( hit => hit.Document.Path ) );
        Assert.All( search.Result.Matches,
            hit =>
        {
            Assert.True( hit.Document.ReadOnly );
            var selection = Assert.IsType<DocumentSelection>( search.SelectionFor( session, hit ) );
            Assert.Equal( hit.Document.Path, selection.Anchor.Path );
            Assert.Equal( hit.Offset, selection.Anchor.SourceOffset );
        } );
        Assert.Equal( buffers, session.Buffers );
        Assert.Equal( version, session.ChangeVersion );
        var saved = search.Result.Matches[ 0 ];
        Assert.Null( search.SelectionFor( session, saved with
        {
            Offset = 0
        } ) );
        session.SetBook( side, await ChapterBook( ( first, "<p>Read <em>this</em>.</p>" ) ) );
        Assert.Null( search.SelectionFor( session, saved ) );
    }

    // #671. Only a match in the exact text that was rendered may be handed to the reader or a bookmark command.
    [ Fact ]
    public async Task ReadingSearchChecksDraftCurrency()
    {
        const string chapter = "draft.xhtml";
        const BookSide side = BookSide.Revision;
        var session = new EditingSession();
        session.SetBook( side, await ChapterBook( ( chapter, "<p>Original</p>" ) ) );
        var buffer = session.Open( side, chapter );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Original", "Čitanje", StringComparison.Ordinal ) );
        var search = Assert.IsType<RenderedBookSearch>( await RenderedBookSearch.FindAsync( session, side, "Čitanje", ct: TestContext.Current.CancellationToken ) );
        var match = Assert.Single( search.Result.Matches );
        Assert.NotNull( search.SelectionFor( session, match ) );
        Assert.True( match.Document.ReadOnly );
        Assert.False( SourceSearch.CaptureInput( session, side, chapter, readOnly: false ).ReadOnly );
        Assert.True( buffer.Modified );
        session.UpdateDraft( buffer, "<invalid" );
        Assert.Null( search.SelectionFor( session, match ) );
    }

    // #655. Switching books can retire a search before the first chapter is captured.
    [ Fact ]
    public async Task ReadingSearchHonorsCancellationAndAbsentBooks()
    {
        var session = new EditingSession();
        Assert.Null( await RenderedBookSearch.FindAsync( session, BookSide.Original, "text", ct: TestContext.Current.CancellationToken ) );
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => RenderedBookSearch.FindAsync( session, BookSide.Original, "text", ct: cancelled.Token ) );
    }
}
