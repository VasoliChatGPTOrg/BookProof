using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.DocumentNavigation.Tests;

public sealed partial class DocumentNavigationSuite
{
    // #684 and #656. Both clients must follow the chapter under the viewport independently of the caret.
    [ Fact( DisplayName = "The status bar and synchronized panes resolve the same active resource and position" ) ]
    public void ResolvesActiveResource()
    {
        const string chapter = "book.xhtml";
        const string next = "next.xhtml";
        const BookSide side = BookSide.Revision;
        var state = new WorkspaceState();
        var view = state.ViewFor( side, chapter );
        var caret = new DocumentLocation( side, chapter, TextOffset: 5 );
        var viewport = new DocumentLocation( side, chapter, TextOffset: 17 );
        view.Position = caret;
        view.Reading = new( viewport, 0.25 );
        Assert.True( DocumentPosition.Resolve( state, side, chapter, true ) == new DocumentPosition( chapter, viewport, 0.25 ) );
        Assert.True( DocumentPosition.Resolve( state, side, chapter, false ) == new DocumentPosition( chapter, caret, 0 ) );
        view.Position = null;
        Assert.True( DocumentPosition.Resolve( state, side, chapter, false ) == new DocumentPosition( chapter, viewport, 0 ) );
        Assert.True( DocumentPosition.Resolve( state, side, null, true ) == default );
        state.ReadingResources[ side ] = next;
        var following = viewport with
        {
            Path = next
        };
        state.ViewFor( side, next ).Reading = new( following, 0.5 );
        Assert.True( DocumentPosition.Resolve( state, side, chapter, true ) == new DocumentPosition( next, following, 0.5 ) );
        Assert.True( DocumentPosition.Resolve( state, side, chapter, false ).Path == chapter );
    }

    // #684 and #667 transfer the original CoreSuite.MarkupAndErrors scenario to its package.
    [ Fact( DisplayName = "Design source mapping gives parser-implied paragraphs no source range and keeps their neighbors mapped" ) ]
    public async Task PreservesImpliedParagraphs()
    {
        // A block inside a paragraph closes it, so the paragraph's own end tag implies an empty paragraph without a source position.
        var source = XhtmlSource( "<p id='before'>Alpha <div>block</div> tail</p><p id='after'>Omega</p>" );
        using var model = new DesignDocument( source );
        var implied = model.Blocks
            .Select( ( block, index ) => ( Block: block, Index: index ) )
            .Where( item => DesignDocument.SourceStart( item.Block ) is null )
            .ToArray();
        Assert.True( implied is [ { Block.LocalName: "p" } ], "The stray end tag did not imply exactly one paragraph" );
        Assert.True( model.CurrentSourceOffset( implied[ 0 ].Block ) is null && model.SourceOffsetAtLocation( new( BookSide.Revision, "book.xhtml" )
        {
            BlockIndex = implied[ 0 ].Index
        } ) is null,
            "The implied paragraph received a source position" );
        var alpha = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var omega = source.IndexOf( "Omega", StringComparison.Ordinal );
        Assert.True( model.LocationAtSource( BookSide.Revision, "book.xhtml", alpha + 2 ) is { ElementId: "before", TextOffset: 2 } && model.LocationAtSource( BookSide.Revision, "book.xhtml", omega + 3 ) is { ElementId: "after", TextOffset: 3 },
            "The paragraphs around the implied one lost their source ranges" );
        using var map = new NavigationMap( NavigationInput.Capture( await StrayEndTagBook(), [] ), NavigationInput.Capture( await StrayEndTagBook(), [] ) );
        Assert.True( map.Map( new( BookSide.Original, "book.xhtml", "after", 2 ), BookSide.Revision )?.Location is { Path: "book.xhtml", ElementId: "after", TextOffset: 2 }, "Navigation did not map across documents with an implied paragraph" );
        return;
        async Task<Book> StrayEndTagBook()
        {
            var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
            await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
            return book;
        }
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Scan pages align to a book by their text despite headers, page numbers, OCR errors and hyphenated line breaks" ) ]
    public async Task AlignsScanText()
    {
        var html = "<html><body>" + string.Concat( Enumerable.Range( 0, 60 ).Select( index => $"<p>{Sentence( index )}</p>" ) ) + "</body></html>";
        var book = await Book.LoadBytesAsync( "aligned.html", Encoding.UTF8.GetBytes( html ), ct: TestContext.Current.CancellationToken );
        var options = new CompareOptions( Scope: TextScope.All );
        var projection = TextProjection.Build( book, options, cancellationToken: TestContext.Current.CancellationToken );
        var alignment = PdfTextAlignment.Build( projection, new( [ .. Enumerable.Range( 1, 6 ).Select( Page ) ] ), options, ct: TestContext.Current.CancellationToken );
        Assert.True( alignment.LocatedPages == 5 && alignment.OffsetOf( 6 ) is null, $"{alignment.LocatedPages} pages were located" );
        Assert.True( Enumerable.Range( 1, 5 ).All( page => alignment.OffsetOf( page ) is { } start && start >= Offset( ( page - 1 ) * 10 ) && start < Offset( ( page - 1 ) * 10 + 1 ) ),
            "A page did not start at its first sentence" );
        Assert.True( alignment.PageAt( Offset( 12 ) + 20 ) == 2 && alignment.PageAt( Offset( 35 ) ) == 4 && alignment.PageAt( Offset( 59 ) ) == 5, "A book position did not resolve to the page that shows its text" );
        var plate = PdfTextAlignment.Build( projection,
            new( [ .. Enumerable.Range( 1, 5 ).Select( page => Page( page == 3 ? 6 : page ) ) ] ),
            options,
            ct: TestContext.Current.CancellationToken );
        Assert.True( plate.LocatedPages == 4 && plate.OffsetOf( 3 ) is { } between && between > plate.OffsetOf( 2 ) && between < plate.OffsetOf( 4 ), "A plate between located pages did not stand between them" );
        return;
        string Sentence( int index ) => $"Sentence {index} reasons about judgement{index} and taste{index} with care.";
        // Six pages of ten sentences; each repeats a running header and ends with its page number. Page 2 breaks a word
        // with a soft hyphen at a line end, page 4 has OCR errors, and page 6 is an unrelated insert.
        string Page( int page ) => page == 6 ? "Plate: an engraving without any of the book's words." : "Critique of Judgement\n" + string.Join( "\n", Enumerable.Range( ( page - 1 ) * 10, 10 ).Select( Sentence ) ).Replace( "judgement12", "judge\u00AD\nment12" ).Replace( "with care", page == 4 ? "w1th caer" : "with care" ) + $"\n{page}";
        int Offset( int sentence ) => projection.Text.IndexOf( $"Sentence {sentence} ", StringComparison.Ordinal );
    }

    // #740: "check source page and highlighted region ... Test damaged scans, empty results, unavailable sources and equal texts". The scan
    // repeats a passage, breaks a word between two lines, misreads a word, and lacks the last passage.
    [ Fact( DisplayName = "A passage has its own lines on the scan among equal ones, a word of the scan its place in the book, and a passage that the scan lacks has none" ) ]
    public async Task FindsPassagesOnScan()
    {
        const string equal = "The same words of judgement stand here twice.";
        string[] passages = [ equal, "Between them reasons the knowledge of taste.", equal, "The engraver adds the one thing nobody else has printed." ];
        var book = await Html( string.Concat( passages.Select( ( text, index ) => $"<p id='p{index}'>{text}</p>" ) ), name: "a.html" );
        const string page = "Running head\r\n" + equal + "\r\nBetween them reasons the know\u00AD\r\nledge of tas7e.\r\n" + equal + "\r\n2";
        var input = NavigationInput.Capture( book, [] );
        using NavigationMap map = new( input, input, new( [ "", page ] ) );
        var last = page.LastIndexOf( equal, StringComparison.Ordinal );
        Assert.Equal( [ new( 14, equal ) ], Lines( 0 ) );
        Assert.Equal( [ "Between them reasons the know\u00AD", "ledge of tas7e." ], Lines( 1 )?.Select( line => line.Text ) );
        // Its full stop is matched to the one that ends the book.
        Assert.Equal( [ new( last, equal[ .. ^ 1 ] ) ], Lines( 2 ) );
        Assert.Null( Lines( 3 ) );
        Assert.True( map.ScanPassageAt( At( 0 ), 1 ) is null && map.FromPdfText( 1, 0, BookSide.Original ) is null );

        // The second half of a broken word is that word, a misread one leads to its neighbour, and the head of the page to its first word.
        var broken = page.IndexOf( "ledge", StringComparison.Ordinal );
        ( int Place, string Passage, int Offset, bool Approximate )[] places = [ ( last + 4, "p2", 4, false ),
            ( broken, "p1", 25, false ),
            ( broken + 10, "p1", 35, true ),
            ( 0, "p0", 0, true ) ];
        foreach ( var ( place, passage, offset, approximate ) in places )
        {
            Assert.Equal( ( passage, offset, approximate ),
                map.FromPdfText( 2, place, BookSide.Revision ) is { } found ? ( found.Location.ElementId, found.Location.TextOffset, found.Approximate ) : default );
        }

        // The misread word has no place of its own, and its passage has one.
        var taste = map.ProjectionText( BookSide.Original )!.IndexOf( "taste", StringComparison.Ordinal );
        Assert.Equal( 2, map.ScanPassageAt( BookSide.Original, taste, 5, 2 )?.Lines.Length );
        return;

        static DocumentLocation At( int index ) => new( BookSide.Original, "a.html", $"p{index}", 2 );

        ImmutableArray<ScanLine>? Lines( int index ) => map.ScanPassageAt( At( index ), 2 )?.Lines;
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Navigation aligns matched tokens across different wrapping inline markup and resource splits" ) ]
    public async Task AlignsWrappedTokens()
    {
        var ( original, revision ) = await SplitRevisionAsync( "<h1>Title</h1><p id='first'>Alpha <em>unchanged</em> text with old ending.</p><p id='last'>Gamma end.</p>", ( "one.html", "<h1>Title</h1>" ), ( "two.html", "<p id='different'>Alpha&#160;  \n<strong>unchanged</strong> text with new ending.</p><p>Gamma end.</p>" ) );
        using var map = MapBooks( original, revision );
        var target = map.Map( new( BookSide.Original, "original.html", "first", 8 ), BookSide.Revision );
        Assert.True( target is { Location: { Path: "two.html", ElementId: "different" }, Approximate: false } );
        using var model = new DesignDocument( revision.Documents[ 1 ].OriginalHtml );
        Assert.True( model.LocationAtSource( BookSide.Revision, "two.html", target.Location.SourceOffset!.Value ).TextOffset == target.Location.TextOffset );
        Assert.True( map.Map( target.Location, BookSide.Original )?.Location is { Path: "original.html", TextOffset: 8 } );
        var comparison = map.Comparison!;
        var raw = comparison.Before.Text.IndexOf( "old", StringComparison.Ordinal );
        Assert.True( NavigationMap.MapOffset( comparison, BookSide.Original, raw ) is { Approximate: true } );
        Assert.True( original.Documents.All( d => !d.Dirty ) && revision.Documents.All( d => !d.Dirty ) );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Navigation snapshots use valid drafts and reject ambiguous absent and unrelated anchors" ) ]
    public async Task CapturesValidDrafts()
    {
        var original = await Html( "<p id='p'>Alpha stable text</p>", name: "a.html" );
        var revision = await Html( "<p id='q'>Alpha stable text</p>", name: "b.html" );
        var buffer = new SourceBuffer( BookSide.Revision, "b.html", revision.Documents[ 0 ].OriginalHtml, false );
        buffer.Update( buffer.Draft.Replace( "Alpha", "Inserted Alpha" ), false );
        buffer.Update( "<html" );
        Assert.True( buffer.Error is not null );
        using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [ buffer ] ) );
        Assert.Equal( 15, map.Map( new( BookSide.Original, "a.html", "p", 6 ), BookSide.Revision )?.Location.TextOffset );
        Assert.True( map.Map( new( BookSide.Original, "a.html", "missing" ), BookSide.Revision ) is null );
        var other = await Html( "<p>Different</p>" );
        using var unrelated = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( other, [] ) );
        Assert.True( unrelated.Map( new( BookSide.Original, "a.html", "p" ), BookSide.Revision ) is null );
        var duplicate = await Html( "<p id='p'>Alpha</p><p id='p'>stable text</p>", name: "dup.html" );
        using var ambiguous = new NavigationMap( NavigationInput.Capture( duplicate, [] ), NavigationInput.Capture( revision, [] ) );
        Assert.True( ambiguous.Map( new( BookSide.Original, "dup.html", "p" ), BookSide.Revision ) is null );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    // The way from a page of the scan to the text is the one SyncPlanner takes when the PDF leads (#611).
    [ Fact( DisplayName = "PDF inverse navigation requires one calibrated physical page and preserves printed labels" ) ]
    public async Task RequiresCalibratedPage()
    {
        using var map = await MapPagesAsync( "<p>Start <span id='i' role='doc-pagebreak' aria-label='i'></span>Alpha.</p><p><span id='ii' role='doc-pagebreak' aria-label='ii'></span>Beta.</p>", "<p>Start Alpha.</p><p id='beta'>Beta.</p>" );
        var mapping = new PageMapping();
        Assert.True( FromPdf( 2, BookSide.Revision ) is null );
        mapping.Calibrate( map.OriginalPages[ 0 ], 1 );
        Assert.Equal( "beta", FromPdf( 2, BookSide.Revision )?.Location.ElementId );
        Assert.Equal( "ii", map.PageFor( new( BookSide.Revision, "revision.html", "beta", 1 ) )?.Label );
        mapping.Calibrate( map.OriginalPages[ 1 ], 1 );
        Assert.True( FromPdf( 1, BookSide.Revision ) is null );
        Assert.True( FromPdf( 3, BookSide.Original ) is null && map.OriginalPages[ 0 ].Label == "i" );
        return;

        NavigationTarget? FromPdf( int physicalPage, BookSide target ) => map.PrintedPagesOn( physicalPage, mapping ) is [ var marker ] ? map.FromPrintedPage( marker, target ) : null;
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Navigation ranges retain exact inline source endpoints and independent footnote scope" ) ]
    public async Task KeepsInlineEndpoints()
    {
        var original = await Html( "<p id='p'>Alpha <em>changed</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup, name: "a.html" );
        var revision = await Html( "<p id='p'>Alpha <em>corrected</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup.Replace( "Tekst", "Changed" ), name: "b.html" );
        using var map = MapBooks( original, revision );
        var comparison = ComparisonEngine.Compare( original, revision, new(), TestContext.Current.CancellationToken );
        var change = comparison.Changes.Single();
        var range = map.RangeAt( comparison.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
        Assert.True( range is { Start: { ElementId: "p", TextOffset: 6 }, End.TextOffset: 15, Truncated: false } );
        var source = revision.Documents[ 0 ].OriginalHtml;
        var selected = source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ];
        Assert.True( selected == "corrected", $"Selected source: {selected}; range: {range}" );
        var notes = ComparisonEngine.Compare( original, revision, new( Scope: TextScope.Footnotes ), TestContext.Current.CancellationToken );
        change = notes.Changes.Single();
        range = map.RangeAt( notes.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
        Assert.True( range.Start is { BlockIndex: 2, TextOffset: 0 } && source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ] == "Changed" );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Navigation ranges stop at source boundaries instead of selecting an unrelated file" ) ]
    public async Task StopsAtSourceBoundaries()
    {
        var split = await SplitRevisionAsync( "<p>First old text</p><p>Second old text</p>", ( "first.html", "<p>First new text</p>" ), ( "second.html", "<p>Second new text</p>" ) );
        using var map = MapBooks( split.Original, split.Revision );
        var range = map.RangeAt( BookSide.Revision, 0, map.Comparison!.After.Text.Length )!;
        Assert.True( range is { Start.Path: "first.html", End.Path: "first.html", Truncated: true } && range.End.SourceOffset > range.Start.SourceOffset );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Printed source labels remain separate from original PDF mapping labels" ) ]
    public async Task SeparatesPrintedLabels()
    {
        using var map = await MapPagesAsync( "<p id='text'><span id='page' role='doc-pagebreak' aria-label='12'></span>Same text.</p>", "<p id='text'><span id='page' role='doc-pagebreak' aria-label='xii'></span>Same text.</p>" );
        var location = new DocumentLocation( BookSide.Revision, "revision.html", "text", 3 )
        {
            BlockIndex = 0
        };
        Assert.True( map.SourcePageAt( location )?.Label == "xii" && map.PageFor( location )?.Label == "12" );
        Assert.True( map.SourcePageAt( new( BookSide.Revision, "revision.html", "missing" ) ) is null );
    }

    // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
    [ Fact( DisplayName = "Loose text outside Design blocks and blocks without compared text still synchronize to the nearest compared text" ) ]
    public async Task MapsLooseText()
    {
        var original = await Book.LoadBytesAsync( "loose.html", [ .. "<html><body><p>Alpha beta gamma.</p>Loose delta epsilon zeta.<p>Eta theta iota.</p></body></html>"u8 ], ct: TestContext.Current.CancellationToken );
        var revision = await ChapterBook( ( "one.xhtml", "<p>Alpha beta gamma.</p><aside id='n1' role='doc-footnote'><p>A shown note.</p></aside><p>Delta epsilon zeta.</p><p>Eta theta iota.</p>" ) );
        using var map = MapBooks( original, revision );
        var loose = map.ProjectionText( BookSide.Original )!.IndexOf( "epsilon", StringComparison.Ordinal );
        Assert.True( map.LocationAt( BookSide.Original, loose )?.Location is { BlockIndex: 1, Path: "loose.html" }, "Loose text did not resolve to the nearest Design block" );
        var note = map.Map( new( BookSide.Revision, "one.xhtml" )
        {
            BlockIndex = 1
        }, BookSide.Original );
        Assert.NotNull( note );
        Assert.True( note.Location is { BlockIndex: 0 or 1 }, $"A shown footnote did not synchronize to the nearest compared text: {note.Location}" );
    }

    // Issue #132 (FLOW-12): heading, ID, page and change navigation work in every layout and scope; this protects
    // auxiliary documents and repeated page labels without IDs outside the lexical comparison.
    [ Fact( DisplayName = "Auxiliary source navigation resolves its own blocks and repeated no-ID page labels outside lexical comparison" ) ]
    public void ResolvesAuxiliarySource()
    {
        const string auxiliary = "<html><head><title>Auxiliary</title></head><body><h1 id='heading'>Appendix</h1><p id='text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>";
        var input = new NavigationInput( "auxiliary", [ new( "main.xhtml", "<html><head><title>Main</title></head><body><p>Main spine.</p></body></html>", true ), new( "aux.xhtml", auxiliary, false ) ], new Dictionary<string, ImmutableArray<byte>>() );
        using var map = new NavigationMap( null, input );
        var offset = auxiliary.LastIndexOf( "<span", StringComparison.Ordinal );
        var location = new DocumentLocation( BookSide.Revision, "aux.xhtml" )
        {
            SourceOffset = offset
        };
        Assert.True( map.Map( location, BookSide.Revision )?.Location is { Path: "aux.xhtml", BlockIndex: 1, TextOffset: 12 } );
        Assert.True( map.SourcePageAt( location ) is { Label: "ix", Document: "aux.xhtml", SourceOffset: not null } );
        Assert.True( map.Map( new( BookSide.Revision, "aux.xhtml", "heading" ), BookSide.Revision )?.Location is { BlockIndex: 0 } );
        Assert.True( map.Map( new( BookSide.Revision, "aux.xhtml", "missing" ), BookSide.Revision ) is null && map.Map( location, BookSide.Original ) is null );
    }

    // #684 and #667. Capture the actual documents without draft overlays, preserving fixture paths.
    private static NavigationMap MapBooks( Book original, Book revision ) => new( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );
    // #684. Both calibrated PDF pages and printed marker labels use the same named HTML inputs.
    private static async Task<NavigationMap> MapPagesAsync( string original, string revision ) => MapBooks( await Html( original, name: "original.html" ), await Html( revision, name: "revision.html" ) );

    private static async Task<( Book Original, Book Revision )> SplitRevisionAsync( string original, params ( string Path, string Body )[] chapters ) => ( await Html( original, name: "original.html" ), await MultiDocumentFixture( chapters ) );

    private static Task<Book> MultiDocumentFixture( params ( string Path, string Body )[] chapters )
    {
        using var memory = new MemoryStream();
        using ( var zip = new ZipArchive( memory, ZipArchiveMode.Create, leaveOpen: true ) )
        {
            void Entry( string path, string data )
            {
                using var writer = new StreamWriter( zip.CreateEntry( path ).Open() );
                writer.Write( data );
            }

            Entry( "META-INF/container.xml", "<container><rootfile full-path='book.opf'/></container>" );
            var manifest = string.Concat( chapters.Select( ( chapter, index ) => $"<item id='chapter{index}' href='{chapter.Path}' media-type='application/xhtml+xml'/>" ) );
            var spine = string.Concat( chapters.Select( ( _, index ) => $"<itemref idref='chapter{index}'/>" ) );
            Entry( "book.opf", $"<package><manifest>{manifest}</manifest><spine>{spine}</spine></package>" );
            foreach ( var ( path, body ) in chapters )
            {
                Entry( path, $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Test</title></head><body>{body}</body></html>" );
            }
        }

        return Book.LoadBytesAsync( "navigation.epub", memory.ToArray(), ct: TestContext.Current.CancellationToken );
    }
}
