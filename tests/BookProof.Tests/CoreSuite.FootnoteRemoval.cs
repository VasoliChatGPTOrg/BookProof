namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string RemovalReferences = "<p xmlns:epub='http://www.idpf.org/2007/ops'>One<a id='r1' epub:type='noteref' href='notes.xhtml#n'>1</a> two<a id='r2' epub:type='noteref' href='notes.xhtml#n'>1</a> end.</p>";
    private const string RemovalNote = "<aside xmlns:epub='http://www.idpf.org/2007/ops' id='n' epub:type='footnote'><p>Shared note</p>" +
        "<a epub:type='backlink' href='chapter.xhtml#r1'>back</a><a epub:type='backlink' href='chapter.xhtml#r2'>back</a></aside><p>After.</p>";

    /// <summary>A session over a chapter and a notes document with both sources open as buffers.</summary>
    private static async Task<( EditingSession Session, SourceBuffer Chapter, SourceBuffer Notes, string ChapterSource, string NotesSource )> NotesSession( string chapter, string notes )
    {
        var session = await RevisionSession( ( "chapter.xhtml", chapter ), ( "notes.xhtml", notes ) ).ConfigureAwait( false );
        var ( chapterBuffer, notesBuffer ) = ( session.Open( BookSide.Revision, "chapter.xhtml" ), session.Open( BookSide.Revision, "notes.xhtml" ) );
        return ( session, chapterBuffer, notesBuffer, chapterBuffer.Draft, notesBuffer.Draft );
    }

    /// <summary>A session whose revision is a book of the given chapters.</summary>
    private static async Task<EditingSession> RevisionSession( params ( string Path, string Body )[] chapters ) => new( new ReviewProject
    {
        After = await ChapterBook( chapters ).ConfigureAwait( false )
    } );

    private async Task FootnoteRemovalChecks()
    {
        await Test( "Remove footnote deletes a shared note's reference and its backlink, keeps the body until its last reference and undoes linked edits together",
            async () =>
            {
                var ( session, chapter, notes, chapterSource, notesSource ) = await NotesSession( RemovalReferences, RemovalNote ).ConfigureAwait( false );
                var first = chapterSource.IndexOf( "id='r1'", StringComparison.Ordinal );
                var preview = SourceFootnotes.DescribeRemoval( FootnoteCatalog.Capture( session ), "chapter.xhtml", first, first );
                Check( preview is { RemovesBody: false, RemainingReferences: 1, NotePath: "notes.xhtml", Label: "1" }, "The preview did not keep a shared body" );

                await session.RemoveFootnoteAsync( chapter, first, first ).ConfigureAwait( false );
                Check( !chapter.Draft.Contains( "r1" ) && chapter.Draft.Contains( "r2" ) && notes.Draft.Contains( "Shared note" )
                       && !notes.Draft.Contains( "#r1" ) && notes.Draft.Contains( "#r2" ),
                    "Removing a shared reference changed the wrong links: " + notes.Draft );

                var second = chapter.Draft.IndexOf( "id='r2'", StringComparison.Ordinal );
                Check( SourceFootnotes.DescribeRemoval( FootnoteCatalog.Capture( session ), "chapter.xhtml", second, second ) is { RemovesBody: true, Text: "Shared note" }, "The last reference did not preview the body" );
                await session.RemoveFootnoteAsync( chapter, second, second ).ConfigureAwait( false );
                Check( !chapter.Draft.Contains( "noteref" ) && !notes.Draft.Contains( "Shared note" ) && notes.Draft.Contains( "<p>After.</p>" ), "The last removal kept the body or lost other text" );

                await session.UndoAsync().ConfigureAwait( false );
                Check( chapter.Draft.Contains( "r2" ) && notes.Draft.Contains( "Shared note" ), "Undo did not restore reference and body together" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( chapter.Draft == chapterSource && notes.Draft == notesSource, "Undo did not restore the original sources" );

                var plain = chapterSource.IndexOf( "end.", StringComparison.Ordinal );
                var refused = false;
                try
                {
                    await session.RemoveFootnoteAsync( chapter, plain, plain ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    refused = true;
                }

                Check( refused && chapter.Draft == chapterSource, "A caret outside any note removed something" );
            } ).ConfigureAwait( false );
    }
}
