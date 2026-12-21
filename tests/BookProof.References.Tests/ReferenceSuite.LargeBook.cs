using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("efficient marker indexing", "background large-book mapping"; transferred from #607's open point "placement scans the
/// whole book per marker (slow on very large books)" and #608's "builds maps on the UI thread for very large books"): the work done for
/// a book of thousands of paragraphs is stated in counted comparisons and counted map builds, so it is the same on every machine. The
/// book is generated; every paragraph has its own words and its own ID inside a named section of its chapter.
/// </summary>
public sealed partial class ReferenceSuite
{
    private const int LargeBookChapters = 80;
    private const int LargeBookParagraphs = 60;

    /// <summary>Every tenth paragraph of a chapter carries a marker or a coordinate.</summary>
    private const int LargeBookMarkedEvery = 10;

    /// <summary>The texts of one generated chapter that have an ID: its section and its paragraphs.</summary>
    private const int LargeChapterNamedTexts = LargeBookParagraphs + 1;

    /// <summary>The indexed texts one marker of the generated book is compared with: its chapter's, and one per chapter for the document.</summary>
    private const int LargeBookTextsPerMarker = LargeBookChapters + LargeChapterNamedTexts;

    private static string LargeChapterPath( int chapter ) => string.Create( CultureInfo.InvariantCulture, $"chapter-{chapter:000}.xhtml" );

    private static string LargeParagraphId( int chapter, int paragraph ) => string.Create( CultureInfo.InvariantCulture, $"c{chapter}p{paragraph}" );

    /// <summary>Six words that stand once in the book; placement matches at most six.</summary>
    private static string LargeParagraphWords( int chapter, int paragraph ) => string.Create( CultureInfo.InvariantCulture, $"Kapitel {chapter} Absatz {paragraph} beginnt hier" );

    private static IEnumerable<int> LargeMarkedParagraphs() => Enumerable.Range( 0, LargeBookParagraphs / LargeBookMarkedEvery ).Select( index => index * LargeBookMarkedEvery );

    private static Task<Book> LargeBook( int chapters ) => ChapterBook( [ .. Enumerable.Range( 0, chapters )
        .Select( chapter => ( LargeChapterPath( chapter ),
            $"<section id='s{chapter}'><h1>Teil</h1>\n" + string.Join( '\n',
                Enumerable.Range( 0, LargeBookParagraphs ).Select( paragraph => $"<p id='{LargeParagraphId( chapter, paragraph )}'>{LargeParagraphWords( chapter, paragraph )} und endet dort.</p>" ) ) + "\n</section>" ) ) ] );

    /// <summary>Places the marked paragraphs of every chapter through one index and returns the comparisons that took.</summary>
    private static long PlaceLargeBookMarkers( Book book, ScanMarkerIndex index, int chapters )
    {
        var before = index.TextsCompared;
        foreach ( var chapter in Enumerable.Range( 0, chapters ) )
        {
            foreach ( var paragraph in LargeMarkedParagraphs() )
            {
                var words = LargeParagraphWords( chapter, paragraph );
                Assert.Equal( new( ScanMarkerPlacementStatus.Placed, new( LargeChapterPath( chapter ), LargeParagraphId( chapter, paragraph ), words ) ),
                    index.Place( words.ToUpperInvariant(), TestContext.Current.CancellationToken ) );
            }
        }

        Assert.Equal( chapters, book.Documents.Count );
        return index.TextsCompared - before;
    }

    // #686 "efficient marker indexing" (from #607: "placement scans the whole book per marker (slow on very large books)"). Protects the
    // amount of work of an import into a large book: the revision's texts are read once, a marker's words are tried against each
    // document's text and against the named elements of the one document that holds them, a marker found nowhere costs one comparison
    // per document, and a book twice as long adds only its documents to a marker's work, not its elements. Every answer stays #607's.
    [ Fact( DisplayName = "Placing the markers of a large book compares each against the documents and one document's elements, not against the whole book" ) ]
    public async Task LargeBookMarkerPlacementWork()
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await LargeBook( LargeBookChapters );
        ScanMarkerIndex index = new( book, ct );
        Assert.Equal( LargeBookChapters * ( 1 + LargeChapterNamedTexts ), index.TextsIndexed );
        Assert.Equal( 0, index.TextsCompared );

        var markers = LargeBookChapters * LargeMarkedParagraphs().Count();
        Assert.Equal( ( long ) markers * LargeBookTextsPerMarker, PlaceLargeBookMarkers( book, index, LargeBookChapters ) );
        Assert.True( LargeBookTextsPerMarker * 30 < index.TextsIndexed, "A marker was compared against a large part of the book" );

        var compared = index.TextsCompared;
        Assert.Equal( ScanMarkerPlacementStatus.NotFound, index.Place( "Kapitel 7 Absatz 7 fehlt hier", ct ).Status );
        Assert.Equal( LargeBookChapters, index.TextsCompared - compared );
        Assert.Equal( ScanMarkerPlacementStatus.TooFewWords, index.Place( "Kapitel 7", ct ).Status );
        Assert.Equal( compared + LargeBookChapters, index.TextsCompared );

        var longer = await LargeBook( LargeBookChapters * 2 );
        ScanMarkerIndex longerIndex = new( longer, ct );
        Assert.Equal( index.TextsIndexed * 2, longerIndex.TextsIndexed );
        Assert.Equal( ( long ) markers * 2 * ( LargeBookTextsPerMarker + LargeBookChapters ), PlaceLargeBookMarkers( longer, longerIndex, LargeBookChapters * 2 ) );
    }

    /// <summary>The large book with an A coordinate on every marked paragraph, numbered in reading order.</summary>
    private static async Task<EditingSession> LargeBookSession()
    {
        var session = new EditingSession( new()
        {
            After = await LargeBook( LargeBookChapters )
        } );
        session.ChangeReferences( session.Project.References,
            ReferenceSystems() with
            {
                Coordinates = [ .. Enumerable.Range( 0, LargeBookChapters )
                .SelectMany( chapter => LargeMarkedParagraphs().Select( paragraph => Coordinate( KantA,
                    Label( LargeLabel( chapter, paragraph ) ),
                    LargeChapterPath( chapter ),
                    LargeParagraphId( chapter, paragraph ),
                    LargeParagraphWords( chapter, paragraph ) ) ) ) ]
            } );
        return session;
    }

    private static string LargeLabel( int chapter, int paragraph ) =>
        ( 1 + chapter * LargeBookParagraphs + paragraph ).ToString( CultureInfo.InvariantCulture );

    // #686 "background large-book mapping" (from #608: "builds maps on the UI thread for very large books") with #686 "inline
    // Design/Code markers". Protects the amount of work for a large book whose status bar, Code view and Design view ask for labels at
    // once: nothing is built until someone asks, everyone who asks while the maps are built shares the one build, a reader who stops
    // waiting neither ends it nor starts it over, reading every document's labels and typing a draft build nothing more, and each
    // change of the references (and its Undo) builds once more, with the labels of the newest state and never an error for the
    // caller whose state was replaced meanwhile.
    [ Fact( DisplayName = "The maps of a large book are built once for all views that ask, and once more only when the book's references change" ) ]
    public async Task LargeBookMapWork()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await LargeBookSession();
        ReferencePositionStatus status = new();
        var first = LargeChapterPath( 0 );
        var last = LargeChapterPath( LargeBookChapters - 1 );
        Assert.False( status.TryPreparedMarkers( session, first, out _ ), "Labels were ready before anyone asked for them" );
        Assert.Equal( 0, status.MapBuilds );

        using CancellationTokenSource impatient = new();
        var abandonedWait = status.MarkersAsync( session, first, impatient.Token );
        var prepared = status.PrepareAsync( session, ct );
        var atPlace = status.LabelsAsync( session, last, OffsetOf( session.Project.After!.GetDocumentSource( last ), LargeParagraphWords( LargeBookChapters - 1, LargeBookMarkedEvery ) ), ct );
        var inDocument = status.MarkersAsync( session, last, ct );
        await impatient.CancelAsync();
        Assert.True( await prepared );
        Assert.Equal( [ KantA.Format( Label( LargeLabel( LargeBookChapters - 1, LargeBookMarkedEvery ) ) ) ], await atPlace );
        Assert.Equal( LargeMarkedParagraphs().Select( paragraph => KantA.Format( Label( LargeLabel( LargeBookChapters - 1, paragraph ) ) ) ), ( await inDocument ).Select( marker => marker.Label ) );
        var waited = await Task.WhenAny( abandonedWait );
        Assert.True( waited.IsCanceled || waited.IsCompletedSuccessfully, "A reader who stopped waiting got an error" );
        Assert.Equal( 1, status.MapBuilds );

        var drawn = Enumerable.Range( 0, LargeBookChapters ).Sum( chapter => Prepared( status, session, LargeChapterPath( chapter ) ).Count( marker => !marker.Ambiguous ) );
        Assert.Equal( session.Project.References.Coordinates.Length, drawn );
        var buffer = session.Open( BookSide.Revision, first );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Teil", "Erster Teil", StringComparison.Ordinal ) );
        Assert.True( Prepared( status, session, first ).IsEmpty, "A draft of a large book got the committed text's labels" );
        Assert.Equal( LargeMarkedParagraphs().Count(), ( await status.MarkersAsync( session, last, ct ) ).Length );
        session.UpdateDraft( buffer, buffer.Baseline );
        Assert.Equal( LargeMarkedParagraphs().Count(), Prepared( status, session, first ).Length );
        Assert.Equal( 1, status.MapBuilds );

        RemoveFirstLargeBookCoordinate( session );
        Assert.False( status.TryPreparedMarkers( session, last, out _ ), "Labels of the earlier references were ready" );
        Assert.True( await status.PrepareAsync( session, ct ) );
        Assert.Equal( ( LargeMarkedParagraphs().Count() - 1, 2 ), ( ( await status.MarkersAsync( session, first, ct ) ).Length, status.MapBuilds ) );

        await session.UndoAsync( ct: ct );
        Assert.Equal( LargeMarkedParagraphs().Count(), ( await status.MarkersAsync( session, last, ct ) ).Length );
        Assert.Equal( 3, status.MapBuilds );

        // The maps asked for here describe references that are replaced before anyone can be sure they are built.
        RemoveFirstLargeBookCoordinate( session );
        var replaced = status.PrepareAsync( session, ct );
        RemoveFirstLargeBookCoordinate( session );
        Assert.True( await status.PrepareAsync( session, ct ) );
        await replaced;
        Assert.Equal( 5, status.MapBuilds );
        Assert.True( await status.PrepareAsync( session, ct ) && status.MapBuilds == 5, "Maps that were ready were built again" );
        Assert.Equal( LargeMarkedParagraphs().Count(), Prepared( status, session, last ).Length );
        Assert.Equal( LargeMarkedParagraphs().Count() - 2, Prepared( status, session, first ).Length );
    }

    // #686 "background large-book mapping" (review of fd2c44040, finding 5): maps that cannot be built must not be built again by
    // every repaint and every caret move. Protects that a failed build stays the answer for its book and references: the request
    // that started it gets the error, drawing is told there is nothing to wait for and gets no labels, later requests get the same
    // error without reading the book again, and changed references are tried once more.
    [ Fact( DisplayName = "Maps that cannot be built are not built again until the book or its references change" ) ]
    public async Task FailedMapBuildIsRemembered()
    {
        var ct = TestContext.Current.CancellationToken;
        const string unclosed = "unclosed.xhtml";
        var session = new EditingSession( new()
        {
            After = await ChapterBook( ( unclosed, "<p id='u'>Eins zwei drei<br></p>" ), ( "sound.xhtml", "<p id='s'>Vier fünf sechs</p>" ) )
        } );
        session.ChangeReferences( session.Project.References,
            ReferenceSystems() with
            {
                Coordinates = [ Coordinate( KantA, Label( "1" ), unclosed, "u", "Eins zwei drei" ), Coordinate( KantA, Label( "2" ), "sound.xhtml", "s", "Vier fünf sechs" ) ]
            } );
        ReferencePositionStatus status = new();
        Assert.False( status.TryPreparedMarkers( session, unclosed, out _ ) );
        var failure = await Assert.ThrowsAnyAsync<Exception>( () => status.PrepareAsync( session, ct ) );
        Assert.IsNotType<OperationCanceledException>( failure, false );
        Assert.True( Prepared( status, session, "sound.xhtml" ).IsEmpty, "Maps that could not be built gave labels" );
        Assert.Same( failure, await Assert.ThrowsAnyAsync<Exception>( () => status.MarkersAsync( session, "sound.xhtml", ct ) ) );
        Assert.Equal( 1, status.MapBuilds );

        RemoveFirstLargeBookCoordinate( session );
        Assert.False( status.TryPreparedMarkers( session, "sound.xhtml", out _ ), "Changed references were not tried again" );
        Assert.Equal( "A2", Assert.Single( await status.MarkersAsync( session, "sound.xhtml", ct ) ).Label.Replace( " ", "", StringComparison.Ordinal ) );
        Assert.Equal( 2, status.MapBuilds );
    }

    private static void RemoveFirstLargeBookCoordinate( EditingSession session )
    {
        var library = session.Project.References;
        session.ChangeReferences( library, library with
        {
            Coordinates = library.Coordinates.RemoveAt( 0 )
        } );
    }
}
