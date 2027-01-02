using System.Globalization;

namespace Vipl.BookProof.App.Tests;

/// <summary>What starts from the page that the reader has turned to, although nobody has clicked in its text (#414).</summary>
public sealed partial class ReadingChecks
{
    // #414 ("Reading progress"), #437 ("progress based on actual document not synthetic count", "Test … clean mode") and the approved mock-up, whose reader status counts the screen and whose bookmark keeps
    // the first character on it. A bookmark was refused until somebody clicked in the text, and the progress stayed at the last click or jump.
    [ AvaloniaFact( DisplayName = "A reader who only turns the pages bookmarks the first whole line on the screen and sees the progress of that page, up to the end of the book" ) ]
    public void BookmarksThePageOnTheScreen()
    {
        var studio = OpenTwoChapterRevision( Chapter( Paragraphs( "first", 1, 60 ) ), Chapter( Paragraphs( "second", 1, 60 ) ) );
        Execute( studio, "panel-bookmarks" );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        var revision = Snapshot( studio.Session.Project.After! );
        AddHere( "book.xhtml" );
        for ( var turn = 0; turn < 3; turn ++ )
        {
            Assert.True( Turns( studio, probe, "read-next-screen" ) );
        }

        AddHere( "book.xhtml" );

        // The wheel can leave the page anywhere in a paragraph, and a line that is cut there is not the place.
        for ( var step = 0; step < 20 && FirstLine( probe ).Offset == 0; step ++ )
        {
            studio.MouseWheel( probe.Scroll.TranslatePoint( new( 200, 200 ), studio )!.Value, new Vector( 0, - 1 ) );
            probe.Settle();
        }

        Assert.True( FirstLine( probe ).Offset > 0, "The test did not reach the inside of a paragraph" );
        AddHere( "book.xhtml" );

        // The page goes on into another chapter, while the chapter of the last click stays the active one.
        TurnUntil( studio, probe, InSecondChapter );
        Execute( studio, "reading-clean" );
        probe.Settle();
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        AddHere( "second.xhtml" );
        Execute( studio, "reading-clean" );
        var more = true;
        while ( more )
        {
            more = Turns( studio, probe, "read-next-screen" );
        }
        CheckProgress( 100, "second.xhtml" );

        // The other workspaces keep their status as it was.
        Execute( studio, "workspace-edit" );
        Pump( studio.PositionStatusTask );
        Assert.DoesNotContain( "%", studio.PositionStatus.Text!, StringComparison.Ordinal );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts && studio.State.Bookmarks.Count == 4 );
        CloseFollowingBook( studio );
        return;

        void AddHere( string path )
        {
            var ( text, offset ) = FirstLine( probe );
            var source = studio.Session.Open( BookSide.Revision, path ).Draft;
            var place = source.IndexOf( text, StringComparison.Ordinal ) + offset;
            Execute( studio, "bookmark-add" );
            var bookmark = studio.State.Bookmarks[ ^ 1 ];
            Assert.True( bookmark is { Length: 0 } && ( bookmark.Path, bookmark.Offset ) == ( path, place ),
                $"The bookmark stands at {bookmark.Path}@{bookmark.Offset} \"{bookmark.Excerpt}\" and not at {path}@{place}: {studio.GlobalStatus.Text}" );
            var documents = studio.Session.Project.After!.Documents;
            var before = documents.TakeWhile( document => document.Path != path ).Sum( document => Length( document.Path ) );
            CheckProgress( ReadingProgress.Percent( ( double ) ( before + place ) / documents.Sum( document => Length( document.Path ) ) ), path );
        }

        int Length( string path ) => studio.Session.Project.After!.GetDocumentSource( path ).Length;

        void CheckProgress( int percent, string path )
        {
            Pump( studio.PositionStatusTask );
            Assert.Equal( UiText.Format( ReadingText.ReadingProgressStatus, percent, path ), Find<TextBlock>( studio, "StudioReadingProgress" ).Text );
            Assert.EndsWith( UiText.Format( ReadingText.ProgressPercent, percent ), studio.PositionStatus.Text, StringComparison.Ordinal );
        }
    }

    // #435 ("Previous/next/go to source label, current range") and #414: the approved mock-up starts from the last page mark above the top of the screen. The commands counted from the last click, so the
    // page after the opening one followed whatever the screen showed, and a mark between two paragraphs did not move the page at all.
    [ AvaloniaFact( DisplayName = "The next and the previous source page start from the page on the screen and begin at its top" ) ]
    public void SourcePagesFollowTheScreen()
    {
        const int pages = 12;
        const int perPage = 5;
        var studio = OpenRevisionSource( Chapter( string.Concat( Enumerable.Range( 1, pages ).Select( page =>
            $"<div id='p{page}' role='doc-pagebreak' aria-label='{page}'></div>" + Paragraphs( "", First( page ), page * perPage ) ) ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        for ( var turn = 0; turn < 3; turn ++ )
        {
            Assert.True( Turns( studio, probe, "read-next-screen" ) );
        }

        var shown = PageOnScreen();
        Assert.InRange( shown, 3, pages - 3 );
        Go( "source-page-next", shown + 1 );
        Go( "source-page-next", shown + 2 );
        Go( "source-page-previous", shown + 1 );

        // Turning on moves the place, and the choice of a page starts there as well.
        Assert.True( Turns( studio, probe, "read-next-screen" ) );
        shown = PageOnScreen();
        Assert.Equal( shown - 1, CancelSourcePageChoice( studio )?.Current );
        Go( "source-page-next", shown + 1 );
        CloseFollowingBook( studio );
        return;

        static int First( int page ) => ( page - 1 ) * perPage + 1;

        int PageOnScreen() => ( NumberOf( FirstLine( probe ).Text ) - 1 ) / perPage + 1;

        void Go( string command, int page )
        {
            Execute( studio, command );
            probe.Settle();
            var ( text, offset ) = FirstLine( probe );
            Assert.True( ( NumberOf( text ), offset ) == ( First( page ), 0 ) && studio.GlobalStatus.Text == UiText.Format( ReadingText.SourcePagePlace, page, page, pages ),
                $"{command} shows \"{text[ .. 20 ]}\" at {offset} and not page {page}: {studio.GlobalStatus.Text}" );
        }
    }

    // #381 (d8117d0c) with #414: "previous/next note" of a reader is the one after the page on the screen. It was the one after the last click.
    [ AvaloniaFact( DisplayName = "The next and the previous note are looked for from the page on the screen" ) ]
    public void NotesFollowTheScreen()
    {
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 4 ) + Reference( 5 ) + Paragraphs( "", 6, 39 ) + Reference( 40 ) + Paragraphs( "", 41, 60 )
            + "<aside id='note' epub:type='footnote'><p>The note.</p></aside>" ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        ReadTo( 12 );
        CheckReached( "next-note", 40, 2 );
        CheckReached( "previous-note", 5, 1 );
        NavigateTo( studio, "previous-note", "book.xhtml", "r5", NavigationText.NoPreviousNote, stays: true );
        ReadTo( 45 );
        CheckReached( "previous-note", 40, 2 );
        CloseFollowingBook( studio );
        return;

        static string Reference( int number ) => $"<p>Paragraph {number} has a note<a id='r{number}' epub:type='noteref' href='#note'>*</a> in it.</p>";

        void ReadTo( int paragraph ) => TurnUntil( studio, probe, text => NumberOf( text ) >= paragraph );

        void CheckReached( string command, int paragraph, int note ) =>
            NavigateTo( studio, command, "book.xhtml", $"r{paragraph}", UiText.Format( NavigationText.NotePlace, note, 2 ) );
    }

    // #414 ("Preserve navigation through workspace transitions") and the approved mock-up, where a bookmark is reached like an entry of the contents: on the page. A bookmark or an annotation took the reader
    // into the source code instead.
    [ AvaloniaFact( DisplayName = "A bookmark and an annotation open on the page, with their text selected and at the top, and Back returns to the page that was left" ) ]
    public void MarksOpenOnThePage()
    {
        const string word = "reader follows";
        var studio = OpenTwoChapterRevision( Chapter( Paragraphs( "first", 1, 4 ) + "<p id='marked'>Paragraph 5 first. The reader follows a mark.</p>" + Paragraphs( "first", 6, 60 ) ), Chapter( Paragraphs( "second", 1, 60 ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        var start = "Paragraph 5 first. The ".Length;
        _ = SelectDesignText( studio, "marked", start, start + word.Length );
        Execute( studio, "bookmark-add", "annotate-highlight" );
        TurnUntil( studio, probe, InSecondChapter );
        Execute( studio, "panel-bookmarks", "bookmark-add" );
        var left = probe.Top;
        var away = FirstLine( probe );
        Assert.True( studio.State.Bookmarks is [ { Excerpt: word, Path: "book.xhtml" }, { Length: 0, Path: "second.xhtml" } ], string.Join( " | ", studio.State.Bookmarks ) );

        SelectIn( "StudioBookmarks", 0 );
        Execute( studio, "bookmark-go" );
        CheckMarked();
        Execute( studio, "contents-back" );
        probe.Settle();
        Assert.Equal( left, probe.Top );
        SelectIn( "StudioBookmarks", 1 );
        Execute( studio, "bookmark-go" );
        probe.Settle();
        Assert.Equal( away, FirstLine( probe ) );

        Execute( studio, "panel-annotations" );
        SelectIn( "StudioAnnotations", 0 );
        Execute( studio, "annotation-go" );
        CheckMarked();
        Assert.Equal( UiText.Format( ReadingText.AnnotationOpened, word ), studio.GlobalStatus.Text );

        // Reading goes on from there: a turn, and a new bookmark at the selected text.
        Execute( studio, "bookmark-add" );
        Assert.True( studio.State.Bookmarks[ ^ 1 ] is { Excerpt: word } );
        Assert.True( Turns( studio, probe, "read-next-screen" ) && FirstLine( probe ).Text.Contains( "first", StringComparison.Ordinal ) );
        CloseFollowingBook( studio );
        return;

        void SelectIn( string list, int index ) => Find<ListBox>( studio, list ).SelectedIndex = index;

        void CheckMarked()
        {
            probe.Settle();
            var marked = DesignParagraphWithId( studio, "marked" );
            Assert.True( studio.State is { Editor: EditorView.Design, ActivePath: "book.xhtml" } && probe.AtTop( marked ),
                $"The page shows \"{FirstLine( probe ).Text[ .. 20 ]}\" in {studio.State.Editor}" );
            Assert.Equal( word, EditableDesignParagraph.DisplayOf( marked )!.SelectedText );
        }
    }

    // #727, "Restore each position". Where Code and Design scroll apart, one of them alone opens where the reader was last, and leaving it wrote that place over its own one. It is the
    // place of that view only after the reader has moved it.
    [ AvaloniaFact( DisplayName = "Code and Design that scroll apart keep their own places over a visit to one of them alone" ) ]
    public void IndependentViewsKeepTheirPlaces()
    {
        var studio = OpenLongBooks();
        Execute( studio, "workspace-edit", "view-split", "split-scroll-link" );
        ReadOn( studio, .4 );
        var design = DesignPlace( studio, BookSide.Revision ).Block;
        var code = CodeOffset();
        foreach ( var view in new[] { "view-code", "view-design", "view-code" } )
        {
            Show( view );
            Show( "view-split" );
            Assert.Equal( design, DesignPlace( studio, BookSide.Revision ).Block );
            Assert.InRange( Math.Abs( CodeOffset() - code ), 0, 2 );
        }

        Show( "view-code" );
        ReadOn( studio, .1 );
        var moved = CodeOffset();
        Assert.True( Math.Abs( moved - code ) > 20 );
        Show( "view-split" );
        Assert.Equal( design, DesignPlace( studio, BookSide.Revision ).Block );
        Assert.InRange( Math.Abs( CodeOffset() - moved ), 0, 2 );
        CloseFollowingBook( studio );
        return;

        double CodeOffset() => studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].VerticalOffset;

        void Show( string view )
        {
            Execute( studio, view );
            Settle( studio );
        }
    }

    /// <summary>The first line that the page shows whole: the text of its paragraph and the offset in it.</summary>
    private static ( string Text, int Offset ) FirstLine( ReadingColumnsProbe probe )
    {
        foreach ( var display in probe.Blocks().Select( EditableDesignParagraph.DisplayOf ).OfType<SelectableTextBlock>() )
        {
            var top = display.TranslatePoint( new( 0, display.Padding.Top ), probe.Flow )!.Value.Y;
            foreach ( var line in display.TextLayout.TextLines )
            {
                if ( top >= probe.Top - 1 )
                    return ( RenderedParagraphText( display ), line.FirstTextSourceIndex );
                top += line.Height;
            }
        }

        throw new InvalidOperationException( "No line of the text begins on the page" );
    }

    /// <summary>Turns the pages until the paragraph of the first whole line is a wanted one.</summary>
    private static void TurnUntil( StudioWindow studio, ReadingColumnsProbe probe, Func<string, bool> wanted )
    {
        while ( !wanted( FirstLine( probe ).Text ) )
        {
            Assert.True( Turns( studio, probe, "read-next-screen" ), "The book ends before the wanted paragraph" );
        }
    }

    private static bool InSecondChapter( string paragraph ) => paragraph.Contains( "second", StringComparison.Ordinal );

    /// <summary>The number that <see cref="Paragraphs"/> gave a paragraph.</summary>
    private static int NumberOf( string paragraph ) => int.Parse( paragraph.Split( ' ' )[ 1 ], CultureInfo.InvariantCulture );
}
