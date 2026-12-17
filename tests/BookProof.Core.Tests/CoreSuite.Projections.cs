using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{

    // Introduced by d76ec3f5 "Freeze resource snapshots and split text projection into focused phases" (no issue
    // cited): every phase keeps the text offsets, styles, page markers and referenced-first note order for each
    // comparison option. Issue #501 (TD-54) removed the inline annotation list, which nothing has read since the
    // MainWindow that drew it was retired (502a5459); page markers and note references stay covered by
    // ReferencePages and ReferencePositions below.
    [ Fact( DisplayName = "Projection phases preserve offsets styles pages and referenced-first note order across every option" ) ]
    public async Task ProjectionPhases()
    {
        var book = await Html( "<p><strong>A\u0301</strong>😀<span id='pg' role='doc-pagebreak' aria-label='7'></span>B<a id='r2' epub:type='noteref' href='#n2'>[2]</a>C<a id='r1' epub:type='noteref' href='#n1'>[1]</a></p>" + "<p class='gone'>Hidden</p>" + "<aside id='n1' epub:type='footnote'><a href='#r1'>back</a><p>First hy\u00adphen</p></aside>" + "<aside id='n2' epub:type='footnote'><a href='#r2'>back</a><p>Second <em>note</em>😀</p><aside id='nested' epub:type='footnote'><p>Nested</p></aside></aside>" + "<aside id='orphan' epub:type='footnote'><p>Orphan</p></aside>", "<style>.gone { display:none }</style>" );
        const string notes = "Second note😀\nFirst hy\u00adphen\nNested\nOrphan\n";
        var variants =
            from scope in Enum.GetValues<TextScope>()
            from includeHidden in new[] { false, true }

            from ignoreWhitespace in new[] { false, true }

            from ignoreSoftHyphens in new[] { false, true }

            select new CompareOptions( ignoreWhitespace, ignoreSoftHyphens, includeHidden, scope );
        foreach ( var options in variants )
        {
            var scope = options.Scope;
            var projection = TextProjection.Build( book, options, cancellationToken: TestContext.Current.CancellationToken );
            var main = "A\u0301😀BC\n" + ( options.IncludeHidden ? "Hidden\n" : "" );
            var expected = scope switch
            {
                TextScope.MainText => main,
                TextScope.Footnotes => notes,
                _ => main + notes
            };
            Assert.True( projection.Text == expected, options + ": " + projection.Text );
            Assert.True( projection.Tokens.All( token => projection.Text.Substring( token.Start, token.Length ) == token.Value ) );
            var scalars = projection.Tokens.Where( token => token.Value == "😀" ).ToArray();
            Assert.True( scalars.Length == ( scope == TextScope.All ? 2 : 1 ) && scalars.All( token => token.Length == 2 ) );
            Assert.True( projection.ReferencePages.Count == 2 && projection.ReferencePages.Values.All( page => page is { Label: "7", Position: 4 } ) );
            if ( scope != TextScope.Footnotes )
            {
                Assert.Contains( projection.Segments, segment => segment.Node.Data == "A\u0301"
                    && segment.Style.Bold
                    && segment is { Start: 0, Length: 2 } );
                Assert.True( projection.ReferencePositions.Values.Order().SequenceEqual( new[] { 5, 6 } ) );
            }

            if ( scope != TextScope.MainText )
            {
                Assert.True( projection.Blocks.Where( block => block.Label.Length > 0 ).Select( block => block.Label ).Distinct().SequenceEqual( new[]
                {
                    "Footnote [2]", "Footnote [1]", "Footnote Unreferenced note nested", "Footnote Unreferenced note orphan"
                } ) );
            }
        }
    }

    [ Fact( DisplayName = "Broken references, missing backlinks and orphan notes are reported" ) ]
    public async Task BrokenReferences()
    {
        var a = await Html( "<p><a epub:type='noteref' href='#absent'>1</a></p>" + FootnoteMarkup );
        var rows = Inspector.Inspect( a, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Contains( rows, x => x.Name == "Broken footnote reference" );
        Assert.Contains( rows, x => x.Name == "Unreferenced footnote" );
        var b = await Html( NoteReferenceMarkup + FootnoteMarkup.Replace( "href='#r1'", "href='#elsewhere'" ) );
        Assert.Contains( Inspector.Inspect( b, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ), x => x.Name == "Missing footnote backlink" );
    }

    [ Fact( DisplayName = "CSS-hidden content can be explicitly included" ) ]
    public async Task HiddenContent()
    {
        var a = await Html( "<p>Vidljivo</p><p class='gone'>Sakriveno</p>", "<style>.gone{display:none}</style>" );
        Assert.DoesNotContain( "Sakriveno", DefaultProjection( a ).Text );
        Assert.Contains( "Sakriveno", TextProjection.Build( a, new CompareOptions( IncludeHidden: true ), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }

    [ Fact( DisplayName = "Script content is excluded and flagged" ) ]
    public async Task ScriptContent()
    {
        var a = await Html( "<p>Text</p><script>alert('junk')</script>" );
        Assert.DoesNotContain( "alert", DefaultProjection( a ).Text );
        Assert.Contains( Inspector.Inspect( a, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ), x => x is { Severity: "Error", Name: "Unapproved element" } );
    }

    [ Fact( DisplayName = "PDF mapping supports offsets, repeated labels and piecewise anchors" ) ]
    public void PdfMapping()
    {
        var pages = new List<PageMarker>
        {
            new( "a#p1", "1", "a", 0, 0 ),
            new( "b#p1", "1", "b", 10, 1 ),
            new( "b#p2", "2", "b", 20, 2 ),
            new( "b#p3", "3", "b", 30, 3 )
        };
        var map = new PageMapping
        {
            Offset = 4
        };
        Assert.Equal( 6, map.Resolve( pages[ 2 ], pages ) );
        map.Calibrate( pages[ 1 ], 10 );
        Assert.Equal( 11, map.Resolve( pages[ 2 ], pages ) );
        map.Calibrate( pages[ 3 ], 15 );
        Assert.Equal( 15, map.Resolve( pages[ 3 ], pages ) );
        Assert.Equal( 5, map.Resolve( pages[ 0 ], pages ) );
    }

    // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): an EPUB
    // entry whose path leaves the archive is refused when the book loads.
    [ Fact( DisplayName = "Archive traversal is rejected" ) ]
    public async Task ArchiveTraversal()
    {
        using var stream = new MemoryStream();
        await using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
        {
            var entry = zip.CreateEntry( "../evil" );
            await using var s = await entry.OpenAsync( cancellationToken: TestContext.Current.CancellationToken );
            s.WriteByte( 1 );
        }

        try
        {
            await Book.LoadBytesAsync( "bad.epub", stream.ToArray(), ct: TestContext.Current.CancellationToken );
            throw new CheckFailedException( "Accepted traversal" );
        }
        catch ( InvalidDataException )
        {
        }
    }

    [ Fact( DisplayName = "Footnotes retain source page mapping" ) ]
    public async Task RetainFootnotes()
    {
        var a = await Html( "<p><a id='p5' role='doc-pagebreak' aria-label='5'></a>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup );
        var p = TextProjection.Build( a, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( "5", p.PageAt( 1 )?.Label );
    }

    [ Fact( DisplayName = "Declared legacy encodings are decoded without mojibake" ) ]
    public async Task LegacyEncoding()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var bytes = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'></head><body><p>č ć š ž đ</p></body></html>" );
        var b = await Book.LoadBytesAsync( "old.html", bytes, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "č ć š ž đ", DefaultProjection( b ).Text );
    }

    [ Fact( DisplayName = "HTML linked stylesheet survives a portable project" ) ]
    public async Task LinkedStyle()
    {
        var dir = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString( "N" ) );
        Directory.CreateDirectory( dir );
        try
        {
            await File.WriteAllTextAsync( Path.Combine( dir, "test.html" ), "<html><head><link rel='stylesheet' href='style.css'></head><body><p class='gone'>hidden</p><p>visible</p></body></html>", cancellationToken: TestContext.Current.CancellationToken );
            await File.WriteAllTextAsync( Path.Combine( dir, "style.css" ), ".gone{display:none}", cancellationToken: TestContext.Current.CancellationToken );
            var b = await Book.LoadAsync( Path.Combine( dir, "test.html" ), ct: TestContext.Current.CancellationToken );
            var project = new ReviewProject
            {
                Before = b
            };
            var path = Path.Combine( dir, "test.bookproof" );
            var restored = await ReopenAtAsync( project, path );
            Assert.True( restored.Before!.Resources.ContainsKey( "style.css" ) );
            Assert.DoesNotContain( "hidden", DefaultProjection( restored.Before ).Text );
        }
        finally
        {
            Directory.Delete( dir, true );
        }
    }
}
