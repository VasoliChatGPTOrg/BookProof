namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task Projections()
    {
        // Introduced by d76ec3f5 "Freeze resource snapshots and split text projection into focused phases" (no issue
        // cited): every phase keeps the text offsets, styles, page markers and referenced-first note order for each
        // comparison option. Issue #501 (TD-54) removed the inline annotation list, which nothing has read since the
        // MainWindow that drew it was retired (502a5459); page markers and note references stay covered by
        // ReferencePages and ReferencePositions below.
        await Test( "Projection phases preserve offsets styles pages and referenced-first note order across every option",
            async () =>
            {
                var book = await Html( "<p><strong>A\u0301</strong>😀<span id='pg' role='doc-pagebreak' aria-label='7'></span>B<a id='r2' epub:type='noteref' href='#n2'>[2]</a>C<a id='r1' epub:type='noteref' href='#n1'>[1]</a></p>" +
                                       "<p class='gone'>Hidden</p>" +
                                       "<aside id='n1' epub:type='footnote'><a href='#r1'>back</a><p>First hy\u00adphen</p></aside>" +
                                       "<aside id='n2' epub:type='footnote'><a href='#r2'>back</a><p>Second <em>note</em>😀</p><aside id='nested' epub:type='footnote'><p>Nested</p></aside></aside>" +
                                       "<aside id='orphan' epub:type='footnote'><p>Orphan</p></aside>", "<style>.gone { display:none }</style>" );
                const string notes = "Second note😀\nFirst hy\u00adphen\nNested\nOrphan\n";
                var variants = from scope in Enum.GetValues<TextScope>()
                               from includeHidden in new[] { false, true }
                               from ignoreWhitespace in new[] { false, true }
                               from ignoreSoftHyphens in new[] { false, true }
                               select new CompareOptions( ignoreWhitespace, ignoreSoftHyphens, includeHidden, scope );
                foreach ( var options in variants )
                {
                    var scope = options.Scope;
                    var projection = TextProjection.Build( book, options );
                    var main = "A\u0301😀BC\n" + ( options.IncludeHidden ? "Hidden\n" : "" );
                    var expected = scope switch
                    {
                        TextScope.MainText => main,
                        TextScope.Footnotes => notes,
                        _ => main + notes
                    };
                    Check( projection.Text == expected, options + ": " + projection.Text );
                    Check( projection.Tokens.All( token => projection.Text.Substring( token.Start, token.Length ) == token.Value ) );
                    var scalars = projection.Tokens.Where( token => token.Value == "😀" ).ToArray();
                    Check( scalars.Length == ( scope == TextScope.All ? 2 : 1 ) && scalars.All( token => token.Length == 2 ) );
                    Check( projection.ReferencePages.Count == 2 && projection.ReferencePages.Values.All( page => page is { Label: "7", Position: 4 } ) );
                    if ( scope != TextScope.Footnotes )
                    {
                        Check( projection.Segments.Any( segment => segment.Node.Data == "A\u0301" && segment.Style.Bold && segment is { Start: 0, Length: 2 } ) );
                        Check( projection.ReferencePositions.Values.Order().SequenceEqual( new[] { 5, 6 } ) );
                    }
                    if ( scope != TextScope.MainText )
                    {
                        Check( projection.Blocks.Where( block => block.Label.Length > 0 ).Select( block => block.Label ).Distinct().SequenceEqual( new[]
                        {
                            "Footnote [2]", "Footnote [1]", "Footnote Unreferenced note nested", "Footnote Unreferenced note orphan"
                        } ) );
                    }
                }
            } );
        await Test( "Negation, punctuation, case and numbers remain significant",
            async () =>
            {
                foreach ( var pair in new[]
                         {
                             ( "nije tačno", "jeste tačno" ),
                             ( "A, B", "A B" ),
                             ( "Kant", "kant" ),
                             ( "1790", "1791" ),
                             ( "č", "ć" )
                         } )
                {
                    Check( Compare( await Html( "<p>" + pair.Item1 + "</p>" ), await Html( "<p>" + pair.Item2 + "</p>" ) ).Changes.Count > 0,
                        pair.ToString() );
                }
            } );
        await Test( "Soft hyphens are configurable",
            async () =>
            {
                var a = await Html( "<p>filo\u00adzofija</p>" );
                var b = await Html( "<p>filozofija</p>" );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( ComparisonEngine.Compare( a, b, new CompareOptions( IgnoreSoftHyphens: false ) ).Changes.Count > 0 );
            } );
        await Test( "Page marker inside a word neither inserts space nor loses identity",
            async () =>
            {
                var a = await Html( "<p>filo<a id='page12' role='doc-pagebreak' aria-label='12'></a>zofija</p>" );
                var b = await Html( "<p>filozofija</p>" );
                var c = Compare( a, b );
                Check( c.Changes.Count == 0 );
                Check( c.Before.Pages.Count == 1 );
                Check( c.Before.Pages[ 0 ].Label == "12" );
                Check( Inspector.CompareSemantics( a, b ).Any( x => x is { Name: "Page marker removed", Severity: "Error" } ) );
            } );
        await Test( "Moving footnote bodies leaves main and note text unchanged",
            async () =>
            {
                var a = await Html( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}<p>Drugo.</p>" );
                var b = await Html( $"<p>Prvo{NoteReferenceMarkup}.</p><p>Drugo.</p>{FootnoteMarkup}" );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( Compare( a, b, TextScope.Footnotes ).Changes.Count == 0 );
                Check( Compare( a, b, TextScope.All ).Changes.Count == 0 );
            } );
        await Test( "Footnote body correction is isolated from main text",
            async () =>
            {
                var a = await Html( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}" );
                var b = await Html( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup.Replace( "Tekst", "Sadržaj" )}" );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( Compare( a, b, TextScope.Footnotes ).Changes.Count == 1 );
            } );
        await Test( "Broken references, missing backlinks and orphan notes are reported",
            async () =>
            {
                var a = await Html( "<p><a epub:type='noteref' href='#absent'>1</a></p>" + FootnoteMarkup );
                var rows = Inspector.Inspect( a, new ValidationProfile() );
                Check( rows.Any( x => x.Name == "Broken footnote reference" ) );
                Check( rows.Any( x => x.Name == "Unreferenced footnote" ) );
                var b = await Html( NoteReferenceMarkup + FootnoteMarkup.Replace( "href='#r1'", "href='#elsewhere'" ) );
                Check( Inspector.Inspect( b, new ValidationProfile() ).Any( x => x.Name == "Missing footnote backlink" ) );
            } );
        await Test( "CSS-hidden content can be explicitly included",
            async () =>
            {
                var a = await Html( "<p>Vidljivo</p><p class='gone'>Sakriveno</p>", "<style>.gone{display:none}</style>" );
                Check( !TextProjection.Build( a, new CompareOptions() ).Text.Contains( "Sakriveno" ) );
                Check( TextProjection.Build( a, new CompareOptions( IncludeHidden: true ) ).Text.Contains( "Sakriveno" ) );
            } );
        await Test( "Script content is excluded and flagged",
            async () =>
            {
                var a = await Html( "<p>Text</p><script>alert('junk')</script>" );
                Check( !TextProjection.Build( a, new CompareOptions() ).Text.Contains( "alert" ) );
                Check( Inspector.Inspect( a, new ValidationProfile() ).Any( x => x is { Severity: "Error", Name: "Unapproved element" } ) );
            } );
        // Imported with the original source (f19c93bd), without an issue: replacing a change keeps the inline element around it
        // and leaves a well-formed document. Issue #500 (TD-53): the serialized document was parsed and the result dropped; the
        // parsed root is checked now.
        await Test( "Replacing a diff preserves inline elements",
            async () =>
            {
                var a = await Html( "<p>Ovo je <i>dobar</i> tekst.</p>" );
                var b = await Html( "<p>Ovo je <i>loš</i> tekst.</p>" );
                var c = Compare( a, b );
                var change = c.Changes.Single();
                TextEditor.Replace( c.After, change.AfterStart, change.AfterLength, change.BeforeText );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( b.Documents[ 0 ].Dom.QuerySelector( "i" )?.TextContent == "dobar" );
                CheckXhtmlDocument( b.Documents[ 0 ].Serialize() );
            } );
        await Test( "Restoring deleted words retains spaces",
            async () =>
            {
                var a = await Html( "<p>We have two books.</p>" );
                var b = await Html( "<p>We have books.</p>" );
                var c = Compare( a, b );
                var change = c.Changes.Single();
                TextEditor.Replace( c.After, change.AfterStart, change.AfterLength, change.BeforeText );
                Check( Compare( a, b ).Changes.Count == 0, b.Documents[ 0 ].Dom.Body!.TextContent );
            } );
        await Test( "PDF mapping supports offsets, repeated labels and piecewise anchors",
            () =>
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
                Check( map.Resolve( pages[ 2 ], pages ) == 6 );
                map.Calibrate( pages[ 1 ], 10 );
                Check( map.Resolve( pages[ 2 ], pages ) == 11 );
                map.Calibrate( pages[ 3 ], 15 );
                Check( map.Resolve( pages[ 3 ], pages ) == 15 );
                Check( map.Resolve( pages[ 0 ], pages ) == 5 );
                return Task.CompletedTask;
            } );
        // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): an EPUB
        // entry whose path leaves the archive is refused when the book loads.
        await Test( "Archive traversal is rejected",
            async () =>
            {
                using var stream = new MemoryStream();
                await using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, true ) )
                {
                    var entry = zip.CreateEntry( "../evil" );
                    await using var s = await entry.OpenAsync();
                    s.WriteByte( 1 );
                }
                try
                {
                    await Book.LoadBytesAsync( "bad.epub", stream.ToArray() );
                    throw new CheckFailedException( "Accepted traversal" );
                }
                catch ( InvalidDataException )
                {
                }
            } );
        await Test( "Review project round-trip keeps books, review state and mapping",
            async () =>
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
                    await p.SaveAsync( temp );
                    var loaded = await ReviewProject.LoadAsync( temp );
                    Check( loaded.Reviewed.Contains( "test" ) );
                    Check( loaded.PageMapping.Offset == 4 );
                    Check( Compare( loaded.Before!, loaded.After! ).Changes.Count == 1 );
                }
                finally
                {
                    File.Delete( temp );
                }
            } );
        await Test( "Randomized word edits preserve the unchanged-book invariant",
            async () =>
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
                    Check( c.Changes.Count > 0 );
                    foreach ( var h in c.Changes.OrderByDescending( x => x.AfterStart ) )
                    {
                        TextEditor.Replace( c.After, h.AfterStart, h.AfterLength, h.BeforeText );
                    }

                    Check( Compare( a, b ).Changes.Count == 0 );
                }
            } );

        await Test( "Footnotes retain source page mapping",
            async () =>
            {
                var a = await Html( "<p><a id='p5' role='doc-pagebreak' aria-label='5'></a>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup );
                var p = TextProjection.Build( a, new CompareOptions( Scope: TextScope.Footnotes ) );
                Check( p.PageAt( 1 )?.Label == "5" );
            } );
        // Introduced with the imported source in commit f19c93bd ("Import BookProof source from supplied archive"); no
        // issue is recorded for it. It protects reporting a moved page marker when the surrounding text is identical.
        await Test( "Moving a page marker is reported even with identical text",
            async () =>
            {
                const string marker = "<a id='p1' role='doc-pagebreak' aria-label='1'></a>";
                var a = await Html( "<p>one " + marker + "two three four five six seven eight nine ten eleven twelve</p>" );
                var b = await Html( "<p>one two three four five six seven " + marker + "eight nine ten eleven twelve</p>" );
                Check( Compare( a, b ).Changes.Count == 0 );
                Check( Inspector.CompareSemantics( a, b ).Any( x => x.Name == "Page context changed" ) );
            } );
        await Test( "Changed note associations are audited outside lexical comparison",
            async () =>
            {
                var a = await Html( "<p>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup );
                var b = await Html( "<p>Text" + NoteReferenceMarkup + ".</p>" + FootnoteMarkup.Replace( "Tekst", "Drugi tekst" ) );
                Check( Inspector.CompareSemantics( a, b ).Any( x => x.Name == "Footnote text changed" ) );
            } );
        await Test( "Declared legacy encodings are decoded without mojibake",
            async () =>
            {
                Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
                var bytes = Encoding.GetEncoding( 1250 ).GetBytes( "<html><head><meta charset='windows-1250'></head><body><p>č ć š ž đ</p></body></html>" );
                var b = await Book.LoadBytesAsync( "old.html", bytes );
                Check( TextProjection.Build( b, new CompareOptions() ).Text.Contains( "č ć š ž đ" ) );
            } );
        // Imported with the original source (f19c93bd), without an issue: an edited EPUB exports XML and keeps unedited resources.
        // Issue #500 (TD-53): the exported document was parsed and the result dropped; the parsed root is checked now.
        await Test( "Edited EPUB remains XML and preserves unedited resources",
            async () =>
            {
                var dir = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );
                var b = await Book.LoadAsync( Path.Combine( dir, "revision.epub" ) );
                var before = b.Resources.ToDictionary( x => x.Key, x => x.Value );
                var p = TextProjection.Build( b, new CompareOptions() );
                var token = p.Tokens.First( x => x.Value == "error" );
                TextEditor.Replace( p, token.Start, token.Length, "correction" );
                var bytes = await b.ExportBytesAsync();
                var loaded = await Book.LoadBytesAsync( "edited.epub", bytes );
                CheckXhtmlDocument( Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
                Check( Book.Decode( loaded.Resources[ "book.xhtml" ] ).Contains( "correction" ) );
                Check( before.Where( x => x.Key != "book.xhtml" ).All( x => loaded.Resources[ x.Key ].SequenceEqual( x.Value ) ) );
                Check( !Book.Decode( loaded.Resources[ "book.xhtml" ] ).Contains( "data-bookproof-injected" ) );
            } );
        await Test( "HTML linked stylesheet survives a portable project",
            async () =>
            {
                var dir = Path.Combine( Path.GetTempPath(), Guid.NewGuid().ToString( "N" ) );
                Directory.CreateDirectory( dir );
                try
                {
                    await File.WriteAllTextAsync( Path.Combine( dir, "test.html" ), "<html><head><link rel='stylesheet' href='style.css'></head><body><p class='gone'>hidden</p><p>visible</p></body></html>" );
                    await File.WriteAllTextAsync( Path.Combine( dir, "style.css" ), ".gone{display:none}" );
                    var b = await Book.LoadAsync( Path.Combine( dir, "test.html" ) );
                    var project = new ReviewProject
                    {
                        Before = b
                    };
                    var path = Path.Combine( dir, "test.bookproof" );
                    await project.SaveAsync( path );
                    var restored = await ReviewProject.LoadAsync( path );
                    Check( restored.Before!.Resources.ContainsKey( "style.css" ) );
                    Check( !TextProjection.Build( restored.Before, new CompareOptions() ).Text.Contains( "hidden" ) );
                }
                finally
                {
                    Directory.Delete( dir, true );
                }
            } );
        // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): footnotes
        // in a document outside the spine are inspected, compared and exported. Issue #512 (TD-65): the EPUB is built
        // through the asynchronous EpubBook fixture.
        await Test( "Footnotes outside the spine are inspected, compared and exportable",
            async () =>
            {
                var b = await EpubBook( "notes.epub", "book.opf", new Dictionary<string, string>
                {
                    [ "book.opf" ] = "<package><metadata/><manifest><item id='main' href='main.xhtml' media-type='application/xhtml+xml'/><item id='notes' href='notes.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='main'/></spine></package>",
                    [ "main.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><p>Main<a id='r' href='notes.xhtml#n' epub:type='noteref'>1</a></p></body></html>",
                    [ "notes.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><aside id='n' epub:type='footnote'><a href='main.xhtml#r'>1</a><p>Note text</p></aside></body></html>"
                } );
                Check( b.Documents.Count == 1 && b.AuxiliaryDocuments.Count == 1 );
                Check( !Inspector.Inspect( b, new ValidationProfile() ).Any( x => x.Name == "Broken footnote reference" ) );
                var p = TextProjection.Build( b, new CompareOptions( Scope: TextScope.Footnotes ) );
                Check( p.Text.Contains( "Note text" ) );
                var token = p.Tokens.First( x => x.Value == "Note" );
                TextEditor.Replace( p, token.Start, token.Length, "Edited" );
                var reloaded = await Book.LoadBytesAsync( "notes.epub", await b.ExportBytesAsync() );
                Check( TextProjection.Build( reloaded, new CompareOptions( Scope: TextScope.Footnotes ) ).Text.Contains( "Edited text" ) );
            } );
    }
}
