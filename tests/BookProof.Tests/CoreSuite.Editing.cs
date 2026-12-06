namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task Editing()
    {
        // Added with the tabbed EPUB source workspace (7f799be3), without an issue: source edits refresh projections, text
        // corrections go through the replacement DOM and the corrected source remains a well-formed document. Issue #500
        // (TD-53): the last step parsed the source and dropped the result; the parsed root is checked now, so the intent is stated.
        await Test( "HTML source edits refresh projections and preserve all other EPUB resources",
            async () =>
            {
                var dir = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );
                var book = await Book.LoadAsync( Path.Combine( dir, "revision.epub" ) ).ConfigureAwait( false );
                var original = book.Resources.ToDictionary( x => x.Key, x => x.Value.ToArray() );
                var source = book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "OCR correction" );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", source ).ConfigureAwait( false );
                Check( TextProjection.Build( book, new CompareOptions() ).Text.Contains( "OCR correction" ) );
                var reload = await Book.LoadBytesAsync( "edited.epub", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reload.GetDocumentSource( "book.xhtml" ) == source, "Applied source formatting was lost" );
                Check( original.Where( x => x.Key != "book.xhtml" ).All( x => reload.Resources[ x.Key ].SequenceEqual( x.Value ) ), "Unrelated resources changed" );
                var projection = TextProjection.Build( book, new CompareOptions() );
                var token = projection.Tokens.First( x => x.Value == "correction" );
                TextEditor.Replace( projection, token.Start, token.Length, "fixed" );
                Check( book.GetDocumentSource( "book.xhtml" ).Contains( "OCR fixed" ), "Text corrections did not use the replacement DOM" );
                CheckXhtmlDocument( book.GetDocumentSource( "book.xhtml" ) );
            } ).ConfigureAwait( false );
        await Test( "Malformed XHTML and non-content source edits are rejected atomically",
            async () =>
            {
                var dir = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );
                var book = await Book.LoadAsync( Path.Combine( dir, "revision.epub" ) ).ConfigureAwait( false );
                var source = book.GetDocumentSource( "book.xhtml" );
                var dom = book.Documents[ 0 ].Dom;
                foreach ( var invalid in new[]
                         {
                             "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Unclosed</body></html>",
                             "<html><body><p>Missing namespace</p></body></html>"
                         } )
                {
                    var rejected = false;
                    try
                    {
                        await book.ReplaceDocumentSourceAsync( "book.xhtml", invalid ).ConfigureAwait( false );
                    }
                    catch ( Exception e ) when ( e is System.Xml.XmlException or InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected );
                    Check( ReferenceEquals( book.Documents[ 0 ].Dom, dom ) );
                    Check( book.GetDocumentSource( "book.xhtml" ) == source );
                }
                var resourceRejected = false;
                try
                {
                    await book.ReplaceDocumentSourceAsync( "book.opf", source ).ConfigureAwait( false );
                }
                catch ( InvalidOperationException )
                {
                    resourceRejected = true;
                }
                Check( resourceRejected );
            } ).ConfigureAwait( false );
        // Introduced by commit 7f799be3 ("Add downloadable desktop builds and tabbed EPUB source workspace"); no issue
        // is recorded for it. It protects outline offsets that point at their own tags with duplicate headings and CRLF
        // line ends.
        await Test( "Source outline offsets target tags, including duplicate headings and CRLF",
            () =>
            {
                const string source = "<!-- <h1>Fake</h1> -->\r\n<html><body><h1>Ćirilica</h1>\r\n<h1>Ćirilica</h1><p id='p2' title='a > b'>Text</p></body></html>";
                var outline = Book.GetSourceOutline( source );
                Check( outline.Count == 3 );
                Check( outline[ 0 ].Offset == source.IndexOf( "<h1>Ćirilica", StringComparison.Ordinal ) );
                Check( outline[ 1 ].Offset == source.LastIndexOf( "<h1>Ćirilica", StringComparison.Ordinal ) );
                Check( source[ outline[ 2 ].Offset .. ].StartsWith( "<p id='p2'", StringComparison.Ordinal ) );
                Check( outline[ 2 ].Id == "p2" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Auxiliary XHTML source edits survive project save and export",
            async () =>
            {
                var dir = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );
                var book = await Book.LoadAsync( Path.Combine( dir, "revision.epub" ) ).ConfigureAwait( false );
                var source = book.GetDocumentSource( "nav.xhtml" ).Replace( "A small editorial test", "Navigation title" );
                await book.ReplaceDocumentSourceAsync( "nav.xhtml", source ).ConfigureAwait( false );
                var project = new ReviewProject
                {
                    After = book
                };
                var temp = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( temp ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( temp ).ConfigureAwait( false );
                    Check( loaded.After!.GetDocumentSource( "nav.xhtml" ) == source );
                    Check( loaded.After.AuxiliaryDocuments.Count == 1 );
                }
                finally
                {
                    File.Delete( temp );
                }
            } ).ConfigureAwait( false );
        await Test( "HTML source edits normalize legacy encoding declarations for UTF-8 export",
            async () =>
            {
                var book = await Html( "<p>Old</p>" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "test.html", "<html><head><meta charset='windows-1250'></head><body><p>č ć ш</p></body></html>" ).ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "test.html", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.Documents[ 0 ].Dom.Body!.TextContent == "č ć ш" );
            } ).ConfigureAwait( false );
        await Test( "Design edits preserve inline tags, links and page marker identities",
            () =>
            {
                using var design = new DesignDocument( "<html xmlns='http://www.w3.org/1999/xhtml'><body><p id='p1'>Ovo je <em>loš</em> tekst <a id='r1' href='#n1'>1</a><span id='pg7' role='doc-pagebreak'></span>.</p></body></html>" );
                design.ReplaceBlockText( design.Blocks[ 0 ], "Ovo je dobar tekst 1." );
                var xml = XDocument.Parse( design.Source );
                Check( design.Source.Contains( "<em>dobar</em>" ) );
                Check( xml.Descendants().Any( e => ( string? ) e.Attribute( "id" ) == "pg7" ) );
                Check( xml.Descendants().Any( e => ( string? ) e.Attribute( "href" ) == "#n1" ) );
                Check( design.Blocks[ 0 ].TextContent == "Ovo je dobar tekst 1." );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Design XHTML text edits survive draft application and export without rewriting surrounding XML",
            async () =>
            {
                const string path = "book.xhtml";
                const string source = """
                                      <?xml version='1.0' encoding='utf-8'?>
                                      <?proof preserve='instruction'?>
                                      <!DOCTYPE html>
                                      <html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' xmlns:proof='urn:proof'>
                                        <head><title>Proof</title></head>
                                        <body>
                                          <p id='p1'>A <em id='word'>bad</em> reading&#46;<a id='ref1' epub:type='noteref' href='#note1'>1</a><span id='pg7' role='doc-pagebreak'/></p>
                                          <p id='blank'></p>
                                          <aside id='note1' epub:type='footnote'><p>Keep the note.</p></aside>
                                          <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'><proof:annotation><![CDATA[x < y]]></proof:annotation></svg>
                                          <p id='script'>Safe <script>value &lt; limit</script> text.</p>
                                        </body>
                                      </html>
                                      <!-- Keep everything outside the edited text. -->
                                      """;
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( path, source ).ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, path );
                using var design = new DesignDocument( buffer.ValidPreview, book, path );
                var paragraph = design.Blocks.Single( block => block.Id == "p1" );
                var blank = design.Blocks.Single( block => block.Id == "blank" );
                var script = design.Blocks.Single( block => block.Id == "script" );
                Check( design.CanEditBlock( paragraph ) && !design.CanEditBlock( script ), "Text must map to XHTML before it can be edited" );

                design.ReplaceBlockText( paragraph, "A better & <clear> reading.1" );
                design.ReplaceBlockText( blank, "New text" );
                design.ReplaceBlockText( blank, "More text" );
                var expected = source.Replace( ">bad</em>", ">better &amp; &lt;clear&gt;</em>" )
                    .Replace( "id='blank'></p>", "id='blank'>More text</p>" );
                Check( design.Source == expected, "Design rewrote XML outside the changed text" );

                session.UpdateDraft( buffer, design.Source );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reopened = await Book.LoadBytesAsync( "verified.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reopened.GetDocumentSource( path ) == expected );
                Check( book.Resources.Where( resource => resource.Key != path ).All( entry => reopened.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
            } ).ConfigureAwait( false );
        await Test( "Shared drafts are atomic, retain invalid source and support Undo/Redo",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                Check( session.Workspace.Mode == WorkMode.Edit && session.Project.Before is null );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var nav = session.Open( BookSide.Revision, "nav.xhtml" );
                var original = buffer.Baseline;
                session.UpdateDraft( buffer, original.Replace( "OCR error", "Edited text" ) );
                session.UpdateDraft( nav, "<html><broken>" );
                Check( nav.Error is not null && nav.ValidPreview == nav.Baseline );
                var rejected = false;
                try
                {
                    await session.ApplyDraftsAsync().ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( session.Project.After, book ) );
                Check( buffer.Draft.Contains( "Edited text" ) );
                nav.Discard();
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "Edited text" ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft == original );
                await session.RedoAsync().ConfigureAwait( false );
                Check( buffer.Draft.Contains( "Edited text" ) );
                Check( book.Resources.Where( x => x.Key != "book.xhtml" ).All( x => x.Value.SequenceEqual( session.Project.After!.Resources[ x.Key ] ) ) );
            } ).ConfigureAwait( false );
        await Test( "Rejected correction leaves revision and Undo history unchanged",
            async () =>
            {
                var before = await Sample( "original.html" ).ConfigureAwait( false );
                var after = await Sample( "revision.epub" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    Before = before,
                    After = after
                } );
                var comparison = ComparisonEngine.Compare( before, after, session.Project.Options );
                var rejected = false;
                try
                {
                    await session.ReplaceChangeAsync( comparison, comparison.Changes[ 0 ], "\0" ).ConfigureAwait( false );
                }
                catch ( Exception e ) when ( e is System.Xml.XmlException or ArgumentException or InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( after, session.Project.After ) && !session.CanUndo );
                Check( !after.AllDocuments.Any( d => d.Dirty ) );
            } ).ConfigureAwait( false );
        await Test( "PDF mapping never clamps invalid or overflowing indices into a plausible page",
            () =>
            {
                var first = new PageMarker( "a#one", "1", "a", 0, 0 );
                var second = new PageMarker( "a#two", "2", "a", 10, 1 );
                var pages = new[] { first, second };
                var map = new PageMapping
                {
                    Offset = - 4
                };
                Check( map.Resolve( first, pages ) is null );
                map.Offset = int.MaxValue;
                Check( map.Resolve( second, pages ) is null );
                map.Calibrate( first, int.MaxValue );
                Check( map.Resolve( second, pages ) is null );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Issue #89 (EDIT-03): a named style generates one reusable CSS rule; exporting it writes one clean rule and
        // preserves imported resources. Issue #512 (TD-65): the EPUB is built through the asynchronous EpubBook fixture.
        await Test( "Named styles export one clean reusable CSS rule and preserve imported resources",
            async () =>
            {
                var book = await EpubBook( "styles.epub", "OPS/package.opf", new Dictionary<string, string>
                {
                    [ "OPS/package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf'><metadata/><manifest><item id='main' href='Text/main.xhtml' media-type='application/xhtml+xml'/><item id='css' href='Styles/bookproof.css' media-type='text/css'/></manifest><spine><itemref idref='main'/></spine></package>",
                    [ "OPS/Text/main.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Book</title><link rel='stylesheet' href='../Styles/bookproof.css'/></head><body><p id='p1' class='prose'>Sample <em>text</em>.</p></body></html>",
                    [ "OPS/Styles/bookproof.css" ] = ".prose { color: #223344; } /* imported */"
                } ).ConfigureAwait( false );
                var imported = book.Resources[ "OPS/Styles/bookproof.css" ].ToArray();
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
                style.Properties[ "color" ] = "#334455";
                style.Properties[ "background-color" ] = "#fff3cc";
                await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                var cssBuffer = session.Open( BookSide.Revision, "OPS/Styles/bookproof-1.css" );
                style.Properties[ "font-size" ] = "1.1em";
                await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                Check( cssBuffer.Draft.Contains( "font-size: 1.1em;" ), "Open stylesheet source stayed stale after Modify style" );
                var reloaded = await Book.LoadBytesAsync( "export.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( imported.SequenceEqual( reloaded.Resources[ "OPS/Styles/bookproof.css" ] ) );
                const string path = "OPS/Styles/bookproof-1.css";
                Check( reloaded.Resources.ContainsKey( path ) );
                var css = Encoding.UTF8.GetString( reloaded.Resources[ path ].AsSpan() );
                var parsed = new AngleSharp.Css.Parser.CssParser().ParseStyleSheet( css );
                Check( parsed.Rules.Count() == 1 && css.Contains( "font-size: 1.1em;" ) && css.Contains( "background-color: #fff3cc;" ) );
                Check( BookStyles.Catalog( reloaded ).Single( s => s.Id == "body" ).Properties[ "color" ] == "#334455" );
                var xml = XDocument.Parse( reloaded.GetDocumentSource( "OPS/Text/main.xhtml" ) );
                Check( xml.Descendants().Count( e => e.Name.LocalName == "link" && ( string? ) e.Attribute( "href" ) == "../Styles/bookproof-1.css" ) == 1 );
                Check( !xml.Descendants().Any( e => e.Attribute( "style" ) is not null ) );
                var manifest = Book.ReadXml( reloaded.Resources[ reloaded.PackagePath! ] );
                Check( manifest.Descendants().Count( e => ( string? ) e.Attribute( "href" ) == "Styles/bookproof-1.css" ) == 1 );
                Check( BookStyles.Catalog( reloaded ).Any( s => s.Id == "class:prose" ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] == "1em" );
                Check( cssBuffer.Draft.Contains( "font-size: 1em;" ) );
                await session.RedoAsync().ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] == "1.1em" );
            } ).ConfigureAwait( false );
        await Test( "Style transactions preserve drafts, reject invalid values atomically and retain text on Undo",
            async () =>
            {
                var session = new EditingSession( new ReviewProject
                {
                    After = await Sample( "revision.epub" ).ConfigureAwait( false )
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Edited before styling" ) );
                var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
                var invalid = style with
                {
                    Properties = new()
                    {
                        [ "font-family" ] = "Georgia; color:red"
                    }
                };
                var rejected = false;
                try
                {
                    await session.ModifyStyleAsync( invalid ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && buffer.Modified && !session.CanUndo && !session.Project.After!.Resources.Keys.Any( k => k.Contains( "bookproof" ) ) );
                await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                Check( !buffer.Modified && buffer.Draft.Contains( "Edited before styling" ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft.Contains( "Edited before styling" ) );
                Check( !session.Project.After!.Resources.Keys.Any( k => k.Contains( "bookproof" ) ) );
                await session.UndoAsync().ConfigureAwait( false );
                Check( buffer.Draft.Contains( "OCR error" ) );
                var nav = session.Open( BookSide.Revision, "nav.xhtml" );
                session.UpdateDraft( nav, "<html><broken>" );
                var previous = session.Project.After;
                rejected = false;
                try
                {
                    await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                }
                catch ( BookOperationRefusedException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( previous, session.Project.After ) && nav.Draft == "<html><broken>" );
            } ).ConfigureAwait( false );
        await Test( "Externally modified named stylesheets are preserved instead of regenerated",
            async () =>
            {
                var session = new EditingSession( new ReviewProject
                {
                    After = await Sample( "revision.epub" ).ConfigureAwait( false )
                } );
                var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] ) with
                {
                    Name = "Body */ alternate"
                };
                await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Name == style.Name );
                var book = session.Project.After!;
                var path = book.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
                var modified = Encoding.UTF8.GetBytes( Encoding.UTF8.GetString( book.Resources[ path ].AsSpan() ) + ".external { color: black; }" );
                book.Resources[ path ] = [ .. modified ];
                Check( BookStyles.Catalog( book ).Single( item => item.Id == "body" ).Name == style.Name );
                var rejected = false;
                try
                {
                    await session.ModifyStyleAsync( style ).ConfigureAwait( false );
                }
                catch ( InvalidDataException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( book, session.Project.After ) && book.Resources[ path ].SequenceEqual( modified ) );
                var css = Book.Decode( book.Resources[ path ] );
                var damaged = Encoding.UTF8.GetBytes( css.Insert( css.IndexOf( '[', StringComparison.Ordinal ), "invalid metadata " ) );
                book.Resources[ path ] = [ .. damaged ];
                Check( BookStyles.Catalog( book ).Any( item => item.Id == BookStyles.BodyId ) && book.Resources[ path ].SequenceEqual( damaged ) );
            } ).ConfigureAwait( false );
        // Issue #90 (EDIT-01): paragraph styles apply semantically; this protects the inline semantics inside a
        // restyled paragraph and a single generated rule per named style.
        await Test( "Paragraph styles preserve inline semantics and generate each named rule once",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { color:#234567; }</style></head><body><p id='target' class='prose keep' xml:lang='en'>Lead <em>text</em> <a href='#target'>reference</a><span role='doc-pagebreak' id='page7' aria-label='7'></span>.</p><ul><li id='item'>List content</li></ul><table><tbody><tr><td id='cell'>Cell content</td></tr></tbody></table></body></html>" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var text = TextProjection.Build( book, new CompareOptions() ).Text;
                foreach ( var style in BookStyles.Defaults )
                {
                    await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), style.Id ).ConfigureAwait( false );
                    var xml = XDocument.Parse( buffer.Draft );
                    var target = xml.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "target" );
                    Check( target.Name.LocalName == style.Tag && target.Descendants().Any( e => e.Name.LocalName == "em" ) );
                    Check( target.Descendants().Any( e => ( string? ) e.Attribute( "href" ) == "#target" ) && target.Descendants().Any( e => ( string? ) e.Attribute( "id" ) == "page7" ) );
                    var classes = ( ( string? ) target.Attribute( "class" ) )!.Split( ' ' );
                    Check( classes.Contains( "prose" ) && classes.Contains( "keep" ) && classes.Count( c => c.StartsWith( "bp-", StringComparison.Ordinal ) ) == 1 );
                    Check( !xml.Descendants().Any( e => e.Attribute( "style" ) is not null ) );
                    Check( TextProjection.Build( session.Project.After!, new CompareOptions() ).Text == text,
                        style.Id + " changed projection: " + System.Text.Json.JsonSerializer.Serialize( TextProjection.Build( session.Project.After!, new CompareOptions() ).Text ) + " vs " + System.Text.Json.JsonSerializer.Serialize( text ) );
                }
                var cssPath = session.Project.After!.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
                var sheet = new AngleSharp.Css.Parser.CssParser().ParseStyleSheet( Encoding.UTF8.GetString( session.Project.After.Resources[ cssPath ].AsSpan() ) );
                Check( sheet.Rules.Count() == 9 );
                await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), "class:keep" ).ConfigureAwait( false );
                Check( XDocument.Parse( buffer.Draft ).Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "target" ).Name.LocalName == "p" );
                await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), "heading-2" ).ConfigureAwait( false );
                await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 2, buffer.Revision ), "quote" ).ConfigureAwait( false );
                var result = XDocument.Parse( buffer.Draft );
                Check( result.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "item" ).Elements().Single().Name.LocalName == "h2" );
                Check( result.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "cell" ).Elements().Single().Name.LocalName == "blockquote" );
                using var design = new DesignDocument( buffer.Draft, session.Project.After, buffer.Path );
                Check( design.Blocks.Count == 3, "List/table containers were rendered twice" );
                Check( DesignDocument.Formatting( design.Blocks[ 1 ] ).GetValueOrDefault( "font-weight" ) is "bold" or "700" );
                Check( !design.Source.Contains( "data-bookproof-injected" ) );
            } ).ConfigureAwait( false );
        // Issue #90 (EDIT-01): paragraph styles apply only to editable revision content; this protects the refusal of
        // originals and stale drafts and the exact source ranges a selection maps to.
        await Test( "Paragraph style selection rejects originals and stale drafts and maps exact source ranges",
            async () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head><title>Title</title></head><body>\r\n<p>First <em>sample</em></p>\r\n<p>Second</p></body></html>";
                using ( var design = new DesignDocument( source ) )
                {
                    Check( design.BlockAtSourceOffset( source.IndexOf( "sample", StringComparison.Ordinal ) ) == 0 );
                    Check( design.BlockAtSourceOffset( source.IndexOf( "Second", StringComparison.Ordinal ) ) == 1 );
                    Check( design.BlockAtSourceOffset( source.IndexOf( "Title", StringComparison.Ordinal ) ) is null );
                    Check( design.BlockAtSourceOffset( source.Length - 1 ) is null );
                }
                var session = new EditingSession( new ReviewProject
                {
                    Before = await Sample( "original.html" ).ConfigureAwait( false ),
                    After = await Sample( "revision.epub" ).ConfigureAwait( false )
                } );
                var previous = session.Project.After;
                var rejected = false;
                try
                {
                    await session.ApplyStyleAsync( new( BookSide.Original, "original.html", 0, 0 ), "heading-1" ).ConfigureAwait( false );
                }
                catch ( InvalidOperationException )
                {
                    rejected = true;
                }
                Check( rejected && ReferenceEquals( previous, session.Project.After ) && !session.CanUndo );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var selection = new ParagraphSelection( BookSide.Revision, buffer.Path, 0, buffer.Revision );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending text" ) );
                rejected = false;
                try
                {
                    await session.ApplyStyleAsync( selection, "heading-1" ).ConfigureAwait( false );
                }
                catch ( InvalidOperationException )
                {
                    rejected = true;
                }
                Check( rejected && buffer.Draft.Contains( "Pending text" ) && !session.CanUndo );
            } ).ConfigureAwait( false );
        await Test( "Default style identity follows catalog tags and created styles stay managed and replaceable",
            async () =>
            {
                foreach ( var style in BookStyles.Defaults.Where( style => style.Id != "subtitle" ) )
                {
                    Check( BookStyles.DefaultIdFor( style.Tag! ) == style.Id, style.Id + " was not the default for " + style.Tag );
                }

                Check( BookStyles.DefaultIdFor( HtmlTags.Paragraph ) == "body" && BookStyles.DefaultIdFor( HtmlTags.Heading3 ) == "heading-3" && BookStyles.DefaultIdFor( HtmlTags.Blockquote ) == "quote",
                    "Persisted default style identifiers changed" );
                Check( BookStyles.DefaultIdFor( HtmlTags.ListItem ) == BookStyles.BodyId && BookStyles.DefaultIdFor( HtmlTags.TableCell ) == BookStyles.BodyId );
                var quote = BookStyles.Defaults.Single( style => style.Id == BookStyles.QuoteId );
                var created = BookStyles.CreateUserStyle( quote, "Izdvojeni citat" );
                var sibling = BookStyles.CreateUserStyle( quote, "Izdvojeni citat" );
                Check( created.Id != sibling.Id && created.ClassName != sibling.ClassName && created is { Tag: HtmlTags.Blockquote, Name: "Izdvojeni citat" } );
                Check( BookStyles.Defaults.All( style => style.Id != created.Id && style.ClassName != created.ClassName ) );
                created.Properties[ CssProperties.Color ] = "#334455";
                Check( !quote.Properties.ContainsKey( CssProperties.Color ), "Created style shared the template declarations" );
                Check( BookStyles.CreateUserStyle( quote with
                {
                    Tag = null
                }, "Bez oznake" ).Tag == HtmlTags.Paragraph );
                BookStyles.Validate( created );

                var session = new EditingSession( new ReviewProject
                {
                    After = await Sample( "revision.epub" ).ConfigureAwait( false )
                } );
                await session.ModifyStyleAsync( created ).ConfigureAwait( false );
                Check( BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == created.Id ).Properties[ CssProperties.Color ] == "#334455" );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), created.Id ).ConfigureAwait( false );
                Check( buffer.Draft.Contains( created.ClassName, StringComparison.Ordinal ) && buffer.Draft.Contains( "<blockquote", StringComparison.Ordinal ) );
                await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), BookStyles.BodyId ).ConfigureAwait( false );
                Check( !buffer.Draft.Contains( created.ClassName, StringComparison.Ordinal ) && buffer.Draft.Contains( "bp-body", StringComparison.Ordinal ),
                    "Replacing a created style left its managed class behind" );
            } ).ConfigureAwait( false );
        // Introduced by commit 0bd75a6d ("Preserve imported style specificity and migrate named CSS catalogs safely");
        // no issue is recorded for it. It protects the specificity of imported styles and the migration of legacy
        // catalogs.
        await Test( "Imported paragraph styles keep common CSS specificity and legacy catalogs migrate safely",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Style specificity</title><style>p.prose { font-size: 12px; color: #123456; }</style></head><body><p class='prose'>Imported paragraph</p></body></html>" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var imported = BookStyles.Catalog( book ).Single( s => s.Id == "class:prose" );
                Check( imported.Tag == "p" && imported.Properties[ "font-size" ] == "12px" );
                imported.Properties[ "font-size" ] = "18pt";
                await session.ModifyStyleAsync( imported ).ConfigureAwait( false );
                using ( var design = new DesignDocument( session.Project.After!.GetDocumentSource( "book.xhtml" ), session.Project.After, "book.xhtml" ) )
                {
                    Check( DesignDocument.Formatting( design.Blocks[ 0 ] )[ "font-size" ] == "24px", "The original p.class rule overrode the edited style" );
                }

                Check( session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "font-size: 12px" ), "Imported CSS was rewritten" );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ).ConfigureAwait( false );
                book = session.Project.After!;
                var path = book.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
                var legacy = Encoding.UTF8.GetString( book.Resources[ path ].AsSpan() ).Replace( "named styles v2", "named styles v1" ).Replace( "p.bp-body {", ".bp-body {" ).Replace( "p.prose {", ".prose {" );
                book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( legacy ) ];
                Check( BookStyles.Catalog( book ).Single( s => s.Id == "class:prose" ).Properties[ "font-size" ] == "18pt" );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ).ConfigureAwait( false );
                var updated = Encoding.UTF8.GetString( session.Project.After!.Resources[ path ].AsSpan() );
                Check( updated.StartsWith( "/* BookProof named styles v2", StringComparison.Ordinal ) && updated.Contains( "p.prose {" ) && updated.Contains( "p.bp-body {" ) );
            } ).ConfigureAwait( false );
    }
}
