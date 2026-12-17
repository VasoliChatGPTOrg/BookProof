using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // #667. Both projection regressions compare the main text and footnote scopes independently.
    private static async Task CheckFootnoteChangesAsync( string source, string revised, int expected, bool checkAll = false )
    {
        var original = await Html( source );
        var revision = await Html( revised );
        Assert.Empty( Compare( original, revision ).Changes );
        Assert.True( Compare( original, revision, TextScope.Footnotes ).Changes.Count == expected );
        if ( checkAll )
        {
            Assert.Empty( Compare( original, revision, TextScope.All ).Changes );
        }
    }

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

    [ Fact( DisplayName = "Negation, punctuation, case and numbers remain significant" ) ]
    public async Task NegationAndPunctuation()
    {
        foreach ( var pair in new[]
        {
            ( "nije tačno", "jeste tačno" ),
            ( "A, B", "A B" ),
            ( "Kant", "kant" ),
            ( "1790", "1791" ),
            ( "č", "ć" )
        }

        )
        {
            Assert.True( Compare( await Html( "<p>" + pair.Item1 + "</p>" ), await Html( "<p>" + pair.Item2 + "</p>" ) ).Changes.Count > 0, pair.ToString() );
        }
    }

    [ Fact( DisplayName = "Soft hyphens are configurable" ) ]
    public async Task SoftHyphens()
    {
        var a = await Html( "<p>filo\u00adzofija</p>" );
        var b = await Html( "<p>filozofija</p>" );
        Assert.Empty( Compare( a, b ).Changes );
        Assert.True( ComparisonEngine.Compare( a, b, new CompareOptions( IgnoreSoftHyphens: false ), ct: TestContext.Current.CancellationToken ).Changes.Count > 0 );
    }

    [ Fact( DisplayName = "Moving footnote bodies leaves main and note text unchanged" ) ]
    public async Task MovingFootnote()
    {
        await CheckFootnoteChangesAsync( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}<p>Drugo.</p>", $"<p>Prvo{NoteReferenceMarkup}.</p><p>Drugo.</p>{FootnoteMarkup}", 0, checkAll: true );
    }

    [ Fact( DisplayName = "Footnote body correction is isolated from main text" ) ]
    public async Task FootnoteBody()
    {
        await CheckFootnoteChangesAsync( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}", $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup.Replace( "Tekst", "Sadržaj" )}", 1 );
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
        Assert.DoesNotContain( "Sakriveno", TextProjection.Build( a, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text );
        Assert.Contains( "Sakriveno", TextProjection.Build( a, new CompareOptions( IncludeHidden: true ), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }

    [ Fact( DisplayName = "Script content is excluded and flagged" ) ]
    public async Task ScriptContent()
    {
        var a = await Html( "<p>Text</p><script>alert('junk')</script>" );
        Assert.DoesNotContain( "alert", TextProjection.Build( a, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text );
        Assert.Contains( Inspector.Inspect( a, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ), x => x is { Severity: "Error", Name: "Unapproved element" } );
    }

    // Imported with the original source (f19c93bd), without an issue: replacing a change keeps the inline element around it
    // and leaves a well-formed document. Issue #500 (TD-53): the serialized document was parsed and the result dropped; the
    // parsed root is checked now.
    [ Fact( DisplayName = "Replacing a diff preserves inline elements" ) ]
    public async Task ReplaceDifference()
    {
        var a = await Html( "<p>Ovo je <i>dobar</i> tekst.</p>" );
        var b = await Html( "<p>Ovo je <i>loš</i> tekst.</p>" );
        var c = Compare( a, b );
        var change = c.Changes.Single();
        TextEditor.Replace( c.After, change.AfterStart, change.AfterLength, change.BeforeText );
        Assert.Empty( Compare( a, b ).Changes );
        Assert.Equal( "dobar", b.Documents[ 0 ].Dom.QuerySelector( "i" )?.TextContent );
        CheckXhtmlDocument( b.Documents[ 0 ].Serialize() );
    }

    [ Fact( DisplayName = "Restoring deleted words retains spaces" ) ]
    public async Task RestoreDeletion()
    {
        var a = await Html( "<p>We have two books.</p>" );
        var b = await Html( "<p>We have books.</p>" );
        var c = Compare( a, b );
        var change = c.Changes.Single();
        TextEditor.Replace( c.After, change.AfterStart, change.AfterLength, change.BeforeText );
        Assert.True( Compare( a, b ).Changes.Count == 0, b.Documents[ 0 ].Dom.Body!.TextContent );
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

    [ Fact( DisplayName = "Review project round-trip keeps books, review state and mapping" ) ]
    public async Task ReviewProjectRoundTrip()
    {
        var a = await Html( "<p>Before</p>" );
        var b = await Html( "<p>After</p>" );
        var p = new ReviewProject
        {
            Before = a,
            After = b,
            Reviewed = [ "test" ],
            PageMapping = new PageMapping
            {
                Offset = 4
            }
        };
        var temp = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await p.SaveAsync( temp, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( temp, cancellationToken: TestContext.Current.CancellationToken );
            Assert.Contains( "test", loaded.Reviewed );
            Assert.Equal( 4, loaded.PageMapping.Offset );
            Assert.Single( Compare( loaded.Before!, loaded.After! ).Changes );
        }
        finally
        {
            File.Delete( temp );
        }
    }

    [ Fact( DisplayName = "Randomized word edits preserve the unchanged-book invariant" ) ]
    public async Task RandomizedDiff()
    {
        var random = new Random( 42 );
        for ( var n = 0; n < 80; n ++ )
        {
            var words = Enumerable.Range( 0, random.Next( 1, 90 ) ).Select( _ => "w" + random.Next( 15 ) ).ToList();
            var edited = words.ToList();
            edited.Insert( random.Next( edited.Count + 1 ), "newword" );
            var a = await Html( "<p>" + string.Join( ' ', words ) + "</p>" );
            var b = await Html( "<p>" + string.Join( ' ', edited ) + "</p>" );
            var c = Compare( a, b );
            Assert.True( c.Changes.Count > 0 );
            foreach ( var h in c.Changes.OrderByDescending( x => x.AfterStart ) )
            {
                TextEditor.Replace( c.After, h.AfterStart, h.AfterLength, h.BeforeText );
            }

            Assert.Empty( Compare( a, b ).Changes );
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
        Assert.Contains( "č ć š ž đ", TextProjection.Build( b, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }

    // Imported with the original source (f19c93bd), without an issue: an edited EPUB exports XML and keeps unedited resources.
    // Issue #500 (TD-53): the exported document was parsed and the result dropped; the parsed root is checked now.
    [ Fact( DisplayName = "Edited EPUB remains XML and preserves unedited resources" ) ]
    public async Task EditedEpub()
    {
        var dir = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );
        var b = await Book.LoadAsync( Path.Combine( dir, "revision.epub" ), ct: TestContext.Current.CancellationToken );
        var before = b.Resources.ToDictionary( x => x.Key, x => x.Value );
        var p = TextProjection.Build( b, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
        var token = p.Tokens.First( x => x.Value == "error" );
        TextEditor.Replace( p, token.Start, token.Length, "correction" );
        var bytes = await b.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var loaded = await Book.LoadBytesAsync( "edited.epub", bytes, ct: TestContext.Current.CancellationToken );
        CheckXhtmlDocument( Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
        Assert.Contains( "correction", Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
        Assert.True( before.Where( x => x.Key != "book.xhtml" ).All( x => loaded.Resources[ x.Key ].SequenceEqual( x.Value ) ) );
        Assert.DoesNotContain( "data-bookproof-injected", Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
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
            await project.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var restored = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( restored.Before!.Resources.ContainsKey( "style.css" ) );
            Assert.DoesNotContain( "hidden", TextProjection.Build( restored.Before, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text );
        }
        finally
        {
            Directory.Delete( dir, true );
        }
    }

    // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): footnotes
    // in a document outside the spine are inspected, compared and exported. Issue #512 (TD-65): the EPUB is built
    // through the asynchronous EpubBook fixture.
    [ Fact( DisplayName = "Footnotes outside the spine are inspected, compared and exportable" ) ]
    public async Task ExternalFootnotes()
    {
        var b = await EpubBook( "notes.epub", "book.opf", new Dictionary<string, string>
        {
            [ "book.opf" ] = "<package><metadata/><manifest><item id='main' href='main.xhtml' media-type='application/xhtml+xml'/><item id='notes' href='notes.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='main'/></spine></package>",
            [ "main.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><p>Main<a id='r' href='notes.xhtml#n' epub:type='noteref'>1</a></p></body></html>",
            [ "notes.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><aside id='n' epub:type='footnote'><a href='main.xhtml#r'>1</a><p>Note text</p></aside></body></html>"
        } );
        Assert.True( b.Documents.Count == 1 && b.AuxiliaryDocuments.Count == 1 );
        Assert.True( Inspector.Inspect( b, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ).All( x => x.Name != "Broken footnote reference" ) );
        var p = TextProjection.Build( b, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Contains( "Note text", p.Text );
        var token = p.Tokens.First( x => x.Value == "Note" );
        TextEditor.Replace( p, token.Start, token.Length, "Edited" );
        var reloaded = await Book.LoadBytesAsync( "notes.epub", await b.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", TextProjection.Build( reloaded, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }
}
