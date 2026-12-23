namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #414 ("previous/next chapter distinct from previous/next heading and screen", "Exact fragment navigation") and #436. The whole book of the Reading workspace stayed where it was
    // when a chapter was opened that the contents name without an anchor, and "Next chapter" then counted from the chapter that was still on the screen.
    [ AvaloniaFact( DisplayName = "Going to a chapter shows its beginning in the whole book, in one column and in several, and the next one goes on from there" ) ]
    public void ChaptersOpenAtTheirBeginning()
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        foreach ( var columns in new[] { 1, 2 } )
        {
            probe.Open( columns );
            Execute( studio, "read-first" );
            GoTo( "read-next-chapter", "second.xhtml" );
            GoTo( "read-next-chapter", "third.xhtml" );
            Execute( studio, "read-next-chapter" );
            Assert.True( studio.State.ActivePath == "third.xhtml" && studio.GlobalStatus.Text == ReadingText.ReadAtLastChapter );
            GoTo( "read-previous-chapter", "second.xhtml" );
            GoTo( "read-previous-chapter", "book.xhtml" );
        }

        CloseFollowingBook( studio );
        return;

        void GoTo( string command, string path )
        {
            Execute( studio, command );
            probe.Settle();
            CheckChapterShown( studio, probe, path );
        }
    }

    /// <summary>The beginning of a chapter stands at the top of the viewport, below the line that names the chapter, or on the last screen of the book.</summary>
    private static void CheckChapterShown( StudioWindow studio, ReadingColumnsProbe probe, string path )
    {
        var first = probe.Placed( probe.Blocks().First( block => ( ( DocumentLocation ) block.Tag! ).Path == path ) );
        var atEnd = probe.Top >= probe.Scroll.Extent.Height - probe.Scroll.Viewport.Height - 1;
        var limit = atEnd || probe.Columns().Length > 1 ? probe.Scroll.Viewport.Height : 60;
        Assert.True( studio.State.ActivePath == path && first.Top >= probe.Top && first.Top < probe.Top + limit,
            $"{path} begins at {first.Top}, and the view shows {probe.Top} to {probe.Bottom} with {studio.State.ActivePath} active" );
    }

    /// <summary>Three chapters with three levels of contents, a title that is used twice and an entry whose place is missing. The last chapter is shorter than a screen.</summary>
    private Book ChaptersBook()
    {
        const string contents = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc' id='contents'><ol>"
            + "<li><a href='book.xhtml'>Opening</a></li>"
            + "<li><a href='second.xhtml'>The crossing</a><ol><li><a href='second.xhtml#ford'>The ford</a><ol><li><a href='second.xhtml#stones'>Remarks</a></li></ol></li>"
            + "<li><a href='second.xhtml#bank'>The far bank</a><ol><li><a href='second.xhtml#camp'>Remarks</a></li><li><a href='second.xhtml#gone'>The lost place</a></li></ol></li></ol></li>"
            + "<li><a href='third.xhtml'>Closing</a></li></ol></nav></body></html>";
        var book = TwoChapterBook( "<h1>Opening</h1>" + Paragraphs( "first", 1, 60 ),
            "<h1>The crossing</h1>" + Paragraphs( "second", 1, 20 ) + "<h2 id='ford'>The ford</h2>" + Paragraphs( "ford", 1, 2 ) + "<h3 id='stones'>Remarks</h3>" + Paragraphs( "stones", 1, 20 )
            + "<h2 id='bank'>The far bank</h2>" + Paragraphs( "bank", 1, 20 ) + "<h3 id='camp'>Remarks</h3>" + Paragraphs( "camp", 1, 20 ) );
        AddSpineDocument( book, "third", "third.xhtml", Chapter( "<h1>Closing</h1><p>The end.</p>" ) );
        Pump( book.ReplaceDocumentSourceAsync( "nav.xhtml", contents ) );
        return book;
    }
}
