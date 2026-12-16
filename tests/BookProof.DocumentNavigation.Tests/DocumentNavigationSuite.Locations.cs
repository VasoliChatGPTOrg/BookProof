using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.DocumentNavigation.Tests;

internal sealed partial class DocumentNavigationSuite
{
    private async Task Locations()
    {
        // #684 and #656. Both clients must follow the chapter under the viewport independently of the caret.
        await Test( "The status bar and synchronized panes resolve the same active resource and position",
            () =>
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
            Check( DocumentPosition.Resolve( state, side, chapter, true ) == new DocumentPosition( chapter, viewport, 0.25 ) );
            Check( DocumentPosition.Resolve( state, side, chapter, false ) == new DocumentPosition( chapter, caret, 0 ) );
            view.Position = null;
            Check( DocumentPosition.Resolve( state, side, chapter, false ) == new DocumentPosition( chapter, viewport, 0 ) );
            Check( DocumentPosition.Resolve( state, side, null, true ) == default );
            state.ReadingResources[ side ] = next;
            var following = viewport with
            {
                Path = next
            };
            state.ViewFor( side, next ).Reading = new( following, 0.5 );
            Check( DocumentPosition.Resolve( state, side, chapter, true ) == new DocumentPosition( next, following, 0.5 ) );
            Check( DocumentPosition.Resolve( state, side, chapter, false ).Path == chapter );
            return Task.CompletedTask;
        } );

        // #684 and #667 transfer the original CoreSuite.MarkupAndErrors scenario to its package.
        await Test( "Design source mapping gives parser-implied paragraphs no source range and keeps their neighbors mapped",
            async () =>
            {
                // A block inside a paragraph closes it, so the paragraph's own end tag implies an empty paragraph without a source position.
                var source = XhtmlSource( "<p id='before'>Alpha <div>block</div> tail</p><p id='after'>Omega</p>" );
                using var model = new DesignDocument( source );
                var implied = model.Blocks
                    .Select( ( block, index ) => ( Block: block, Index: index ) )
                    .Where( item => DesignDocument.SourceStart( item.Block ) is null )
                    .ToArray();
                Check( implied is [ { Block.LocalName: "p" } ], "The stray end tag did not imply exactly one paragraph" );
                Check( model.CurrentSourceOffset( implied[ 0 ].Block ) is null
                       && model.SourceOffsetAtLocation( new( BookSide.Revision, "book.xhtml" )
                       {
                           BlockIndex = implied[ 0 ].Index
                       } ) is null,
                    "The implied paragraph received a source position" );
                var alpha = source.IndexOf( "Alpha", StringComparison.Ordinal );
                var omega = source.IndexOf( "Omega", StringComparison.Ordinal );
                Check( model.LocationAtSource( BookSide.Revision, "book.xhtml", alpha + 2 ) is { ElementId: "before", TextOffset: 2 }
                       && model.LocationAtSource( BookSide.Revision, "book.xhtml", omega + 3 ) is { ElementId: "after", TextOffset: 3 },
                    "The paragraphs around the implied one lost their source ranges" );

                using var map = new NavigationMap( NavigationInput.Capture( await StrayEndTagBook(), [] ), NavigationInput.Capture( await StrayEndTagBook(), [] ) );
                Check( map.Map( new( BookSide.Original, "book.xhtml", "after", 2 ), BookSide.Revision )?.Location is { Path: "book.xhtml", ElementId: "after", TextOffset: 2 },
                    "Navigation did not map across documents with an implied paragraph" );
                return;

                async Task<Book> StrayEndTagBook()
                {
                    var book = await LoadSourceSample( "revision.epub" );
                    await book.ReplaceDocumentSourceAsync( "book.xhtml", source );
                    return book;
                }
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Scan pages align to a book by their text despite headers, page numbers, OCR errors and hyphenated line breaks",
            async () =>
            {
                var html = "<html><body>" + string.Concat( Enumerable.Range( 0, 60 ).Select( index => $"<p>{Sentence( index )}</p>" ) ) + "</body></html>";
                var book = await Book.LoadBytesAsync( "aligned.html", Encoding.UTF8.GetBytes( html ) );
                var options = new CompareOptions( Scope: TextScope.All );
                var projection = TextProjection.Build( book, options );

                var alignment = PdfTextAlignment.Build( projection, new( [ .. Enumerable.Range( 1, 6 ).Select( Page ) ] ), options );
                Check( alignment.LocatedPages == 5 && alignment.OffsetOf( 6 ) is null, $"{alignment.LocatedPages} pages were located" );
                Check( Enumerable.Range( 1, 5 ).All( page => alignment.OffsetOf( page ) is { } start && start >= Offset( ( page - 1 ) * 10 ) && start < Offset( ( page - 1 ) * 10 + 1 ) ),
                    "A page did not start at its first sentence" );
                Check( alignment.PageAt( Offset( 12 ) + 20 ) == 2 && alignment.PageAt( Offset( 35 ) ) == 4 && alignment.PageAt( Offset( 59 ) ) == 5,
                    "A book position did not resolve to the page that shows its text" );
                var plate = PdfTextAlignment.Build( projection, new( [ .. Enumerable.Range( 1, 5 ).Select( page => Page( page == 3 ? 6 : page ) ) ] ), options );
                Check( plate.LocatedPages == 4 && plate.OffsetOf( 3 ) is { } between && between > plate.OffsetOf( 2 ) && between < plate.OffsetOf( 4 ),
                    "A plate between located pages did not stand between them" );
                return;

                string Sentence( int index ) => $"Sentence {index} reasons about judgement{index} and taste{index} with care.";

                // Six pages of ten sentences; each repeats a running header and ends with its page number. Page 2 breaks a word
                // with a soft hyphen at a line end, page 4 has OCR errors, and page 6 is an unrelated insert.
                string Page( int page ) => page == 6
                    ? "Plate: an engraving without any of the book's words."
                    : "Critique of Judgement\n" + string.Join( "\n", Enumerable.Range( ( page - 1 ) * 10, 10 ).Select( Sentence ) )
                        .Replace( "judgement12", "judge\u00AD\nment12" )
                        .Replace( "with care", page == 4 ? "w1th caer" : "with care" ) + $"\n{page}";

                int Offset( int sentence ) => projection.Text.IndexOf( $"Sentence {sentence} ", StringComparison.Ordinal );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Navigation aligns matched tokens across different wrapping inline markup and resource splits",
            async () =>
            {
                var ( original, revision ) = await SplitRevisionAsync( "<h1>Title</h1><p id='first'>Alpha <em>unchanged</em> text with old ending.</p><p id='last'>Gamma end.</p>",
                    ( "one.html", "<h1>Title</h1>" ),
                    ( "two.html", "<p id='different'>Alpha&#160;  \n<strong>unchanged</strong> text with new ending.</p><p>Gamma end.</p>" ) );
                using var map = MapBooks( original, revision );
                var target = map.Map( new( BookSide.Original, "original.html", "first", 8 ), BookSide.Revision );
                Check( target is { Location: { Path: "two.html", ElementId: "different" }, Approximate: false } );
                using var model = new DesignDocument( revision.Documents[ 1 ].OriginalHtml );
                Check( model.LocationAtSource( BookSide.Revision, "two.html", target!.Location.SourceOffset!.Value ).TextOffset == target.Location.TextOffset );
                Check( map.Map( target.Location, BookSide.Original )?.Location is { Path: "original.html", TextOffset: 8 } );
                var comparison = map.Comparison!;
                var raw = comparison.Before.Text.IndexOf( "old", StringComparison.Ordinal );
                Check( NavigationMap.MapOffset( comparison, BookSide.Original, raw ) is { Approximate: true } );
                Check( original.Documents.All( d => !d.Dirty ) && revision.Documents.All( d => !d.Dirty ) );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Navigation snapshots use valid drafts and reject ambiguous absent and unrelated anchors",
            async () =>
            {
                var original = await Html( "<p id='p'>Alpha stable text</p>", name: "a.html" );
                var revision = await Html( "<p id='q'>Alpha stable text</p>", name: "b.html" );
                var buffer = new SourceBuffer( BookSide.Revision, "b.html", revision.Documents[ 0 ].OriginalHtml, false );
                buffer.Update( buffer.Draft.Replace( "Alpha", "Inserted Alpha" ), false );
                buffer.Update( "<html" );
                Check( buffer.Error is not null );
                using var map = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [ buffer ] ) );
                Check( map.Map( new( BookSide.Original, "a.html", "p", 6 ), BookSide.Revision )?.Location.TextOffset == 15 );
                Check( map.Map( new( BookSide.Original, "a.html", "missing" ), BookSide.Revision ) is null );
                var other = await Html( "<p>Different</p>" );
                using var unrelated = new NavigationMap( NavigationInput.Capture( original, [] ), NavigationInput.Capture( other, [] ) );
                Check( unrelated.Map( new( BookSide.Original, "a.html", "p" ), BookSide.Revision ) is null );
                var duplicate = await Html( "<p id='p'>Alpha</p><p id='p'>stable text</p>", name: "dup.html" );
                using var ambiguous = new NavigationMap( NavigationInput.Capture( duplicate, [] ), NavigationInput.Capture( revision, [] ) );
                Check( ambiguous.Map( new( BookSide.Original, "dup.html", "p" ), BookSide.Revision ) is null );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "PDF inverse navigation requires one calibrated physical page and preserves printed labels",
            async () =>
            {
                using var map = await MapPagesAsync( "<p>Start <span id='i' role='doc-pagebreak' aria-label='i'></span>Alpha.</p><p><span id='ii' role='doc-pagebreak' aria-label='ii'></span>Beta.</p>",
                    "<p>Start Alpha.</p><p id='beta'>Beta.</p>" );
                var mapping = new PageMapping();
                Check( map.FromPdf( 2, mapping, BookSide.Revision ) is null );
                mapping.Calibrate( map.OriginalPages[ 0 ], 1 );
                Check( map.FromPdf( 2, mapping, BookSide.Revision )?.Location.ElementId == "beta" );
                Check( map.PageFor( new( BookSide.Revision, "revision.html", "beta", 1 ) )?.Label == "ii" );
                mapping.Calibrate( map.OriginalPages[ 1 ], 1 );
                Check( map.FromPdf( 1, mapping, BookSide.Revision ) is null );
                Check( map.FromPdf( 3, mapping, BookSide.Original ) is null && map.OriginalPages[ 0 ].Label == "i" );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Navigation ranges retain exact inline source endpoints and independent footnote scope",
            async () =>
            {
                var original = await Html( "<p id='p'>Alpha <em>changed</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup, name: "a.html" );
                var revision = await Html( "<p id='p'>Alpha <em>corrected</em> text.</p><p>With" + NoteReferenceMarkup + "</p>" + FootnoteMarkup.Replace( "Tekst", "Changed" ), name: "b.html" );
                using var map = MapBooks( original, revision );
                var comparison = Compare( original, revision );
                var change = comparison.Changes.Single();
                var range = map.RangeAt( comparison.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
                Check( range is { Start: { ElementId: "p", TextOffset: 6 }, End.TextOffset: 15, Truncated: false } );
                var source = revision.Documents[ 0 ].OriginalHtml;
                var selected = source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ];
                Check( selected == "corrected", $"Selected source: {selected}; range: {range}" );
                var notes = Compare( original, revision, TextScope.Footnotes );
                change = notes.Changes.Single();
                range = map.RangeAt( notes.After, BookSide.Revision, change.AfterStart, change.AfterLength )!;
                Check( range.Start is { BlockIndex: 2, TextOffset: 0 } && source[ range.Start.SourceOffset!.Value .. range.End.SourceOffset!.Value ] == "Changed" );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Navigation ranges stop at source boundaries instead of selecting an unrelated file",
            async () =>
            {
                var split = await SplitRevisionAsync( "<p>First old text</p><p>Second old text</p>",
                    ( "first.html", "<p>First new text</p>" ), ( "second.html", "<p>Second new text</p>" ) );
                using var map = MapBooks( split.Original, split.Revision );
                var range = map.RangeAt( BookSide.Revision, 0, map.Comparison!.After.Text.Length )!;
                Check( range is { Start.Path: "first.html", End.Path: "first.html", Truncated: true } && range.End.SourceOffset > range.Start.SourceOffset );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Printed source labels remain separate from original PDF mapping labels",
            async () =>
            {
                using var map = await MapPagesAsync( "<p id='text'><span id='page' role='doc-pagebreak' aria-label='12'></span>Same text.</p>",
                    "<p id='text'><span id='page' role='doc-pagebreak' aria-label='xii'></span>Same text.</p>" );
                var location = new DocumentLocation( BookSide.Revision, "revision.html", "text", 3 )
                {
                    BlockIndex = 0
                };
                Check( map.SourcePageAt( location )?.Label == "xii" && map.PageFor( location )?.Label == "12" );
                Check( map.SourcePageAt( new( BookSide.Revision, "revision.html", "missing" ) ) is null );
            } );

        // #684 and #667 transfer the original CoreSuite.NavigationAndValidation scenario to its package.
        await Test( "Loose text outside Design blocks and blocks without compared text still synchronize to the nearest compared text",
            async () =>
            {
                var original = await Book.LoadBytesAsync( "loose.html",
                    [ .. "<html><body><p>Alpha beta gamma.</p>Loose delta epsilon zeta.<p>Eta theta iota.</p></body></html>"u8 ] );
                var revision = await ChapterBook( ( "one.xhtml",
                    "<p>Alpha beta gamma.</p><aside id='n1' role='doc-footnote'><p>A shown note.</p></aside><p>Delta epsilon zeta.</p><p>Eta theta iota.</p>" ) );
                using var map = MapBooks( original, revision );
                var loose = map.ProjectionText( BookSide.Original )!.IndexOf( "epsilon", StringComparison.Ordinal );
                Check( map.LocationAt( BookSide.Original, loose )?.Location is { BlockIndex: 1, Path: "loose.html" },
                    "Loose text did not resolve to the nearest Design block" );
                var note = map.Map( new( BookSide.Revision, "one.xhtml" )
                {
                    BlockIndex = 1
                }, BookSide.Original );
                Check( note?.Location is { BlockIndex: 0 or 1 }, $"A shown footnote did not synchronize to the nearest compared text: {note?.Location}" );
            } );

        // Issue #132 (FLOW-12): heading, ID, page and change navigation work in every layout and scope; this protects
        // auxiliary documents and repeated page labels without IDs outside the lexical comparison.
        await Test( "Auxiliary source navigation resolves its own blocks and repeated no-ID page labels outside lexical comparison",
            () =>
            {
                const string auxiliary = "<html><head><title>Auxiliary</title></head><body><h1 id='heading'>Appendix</h1><p id='text'><span role='doc-pagebreak' aria-label='iv'></span>First text. <span role='doc-pagebreak' aria-label='ix'></span>Later text.</p></body></html>";
                var input = new NavigationInput( "auxiliary", [ new( "main.xhtml", "<html><head><title>Main</title></head><body><p>Main spine.</p></body></html>", true ), new( "aux.xhtml", auxiliary, false ) ], new Dictionary<string, ImmutableArray<byte>>() );
                using var map = new NavigationMap( null, input );
                var offset = auxiliary.LastIndexOf( "<span", StringComparison.Ordinal );
                var location = new DocumentLocation( BookSide.Revision, "aux.xhtml" )
                {
                    SourceOffset = offset
                };
                Check( map.Map( location, BookSide.Revision )?.Location is { Path: "aux.xhtml", BlockIndex: 1, TextOffset: 12 } );
                Check( map.SourcePageAt( location ) is { Label: "ix", Document: "aux.xhtml", SourceOffset: not null } );
                Check( map.Map( new( BookSide.Revision, "aux.xhtml", "heading" ), BookSide.Revision )?.Location is { BlockIndex: 0 } );
                Check( map.Map( new( BookSide.Revision, "aux.xhtml", "missing" ), BookSide.Revision ) is null && map.Map( location, BookSide.Original ) is null );
                return Task.CompletedTask;
            } );
    }

    // #684 and #667. Capture the actual documents without draft overlays, preserving fixture paths.
    private static NavigationMap MapBooks( Book original, Book revision ) =>
        new( NavigationInput.Capture( original, [] ), NavigationInput.Capture( revision, [] ) );

    // #684. Both calibrated PDF pages and printed marker labels use the same named HTML inputs.
    private static async Task<NavigationMap> MapPagesAsync( string original, string revision ) =>
        MapBooks( await Html( original, name: "original.html" ), await Html( revision, name: "revision.html" ) );

    private static async Task<( Book Original, Book Revision )> SplitRevisionAsync( string original, params ( string Path, string Body )[] chapters ) =>
        ( await Html( original, name: "original.html" ), await MultiDocumentFixture( chapters ) );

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
        return Book.LoadBytesAsync( "navigation.epub", memory.ToArray() );
    }
}
