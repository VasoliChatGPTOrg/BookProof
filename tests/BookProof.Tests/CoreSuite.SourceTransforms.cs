namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SourceTransforms()
    {
        await Test( "Incremental comparison reuses stable outer regions and retains a changed original anchor",
            async () =>
            {
                var body = string.Join( "",
                    Enumerable.Range( 0, 120 ).Select( i => $"<p id='p{i}'>Paragraph {i} alpha{i} beta{i} gamma{i} delta{i} epsilon{i} zeta{i} eta{i} theta{i} final{i}.</p>" ) );
                var before = await Html( body, name: "original.html" ).ConfigureAwait( false );
                var text = body.Replace( "gamma20", "changed20" ).Replace( "gamma80", "changed80" );
                var after = await Html( text, name: "revision.html" ).ConfigureAwait( false );
                var previous = ComparisonEngine.Compare( before, after, new() );
                var selected = previous.Changes.Last();
                var revised = await Html( text.Replace( "gamma50", "changed50" ), name: "revision.html" ).ConfigureAwait( false );
                var updated = ComparisonEngine.Update( previous, before, revised, new() );
                var full = ComparisonEngine.Compare( before, revised, new() );
                Check( updated.Changes.SequenceEqual( full.Changes ) );
                Check( updated.RecomputedTokens < full.RecomputedTokens / 2 );
                Check( ComparisonEngine.RetainSelection( previous, selected, updated )?.Fingerprint == selected.Fingerprint );
                var edited = await Html( text.Replace( "changed80", "revised80" ), name: "revision.html" ).ConfigureAwait( false );
                var next = ComparisonEngine.Update( previous, before, edited, new() );
                var retained = ComparisonEngine.RetainSelection( previous, selected, next );
                Check( retained is not null && retained.BeforeStart == selected.BeforeStart && retained.Fingerprint != selected.Fingerprint );
                var resolved = await Html( text.Replace( "changed80", "gamma80" ), name: "revision.html" ).ConfigureAwait( false );
                Check( ComparisonEngine.RetainSelection( previous, selected, ComparisonEngine.Update( previous, before, resolved, new() ) ) is null );
                for ( var round = 0; round < 12; round ++ )
                {
                    var current = await Html( body.Replace( $"gamma{10 + round * 8}", $"updated{round} čćž" ), name: "revision.html" ).ConfigureAwait( false );
                    var actual = ComparisonEngine.Update( previous, before, current, new() );
                    var expected = ComparisonEngine.Compare( before, current, new() );
                    Check( actual.Changes.SequenceEqual( expected.Changes ), "Incremental result differs from a fresh comparison." );
                    previous = actual;
                }
            } ).ConfigureAwait( false );
        // Issue #138 (DIFF-13): after revision edits only the necessary diff regions are recomputed; repeated anchors fall
        // back to a full comparison, and changed options invalidate the incremental state.
        await Test( "Incremental comparison falls back for repeated anchors and invalidates changed options",
            async () =>
            {
                var repeated = Enumerable.Repeat( "<p>The same repeated sentence has many common words and no unique textual anchor at all.</p>", 100 ).ToArray();
                var before = await Html( string.Concat( repeated ) ).ConfigureAwait( false );
                var old = ComparisonEngine.Compare( before, before, new() );
                repeated[ 50 ] = "<p>A changed sentence with punctuation!</p>";
                var after = await Html( string.Concat( repeated ) ).ConfigureAwait( false );
                var updated = ComparisonEngine.Update( old, before, after, new() );
                var full = ComparisonEngine.Compare( before, after, new() );
                Check( updated.Changes.SequenceEqual( full.Changes ) && updated.RecomputedTokens == full.RecomputedTokens );
                var options = new CompareOptions( IgnoreWhitespace: false );
                var changed = ComparisonEngine.Update( updated, before, after, options );
                Check( changed.Changes.SequenceEqual( ComparisonEngine.Compare( before, after, options ).Changes ) );
                using var cancel = new CancellationTokenSource();
                await cancel.CancelAsync().ConfigureAwait( false );
                try
                {
                    ComparisonEngine.Update( old, before, after, new(), cancel.Token );
                    throw new CheckFailedException( "Ignored cancellation" );
                }
                catch ( OperationCanceledException )
                {
                }
            } ).ConfigureAwait( false );
        await Test( "PDF reference rectangles validate explicit coordinates and persist their exact source identity",
            async () =>
            {
                var hash = new string( 'A', 64 );
                var region = new PdfReferenceRegion( hash, 2, .1, .2, .3, .4 );
                Check( region.IsValid( 3 ) );
                Check( !( region with
                {
                    X = .9
                } ).IsValid( 3 ) && !( region with
                {
                    Width = 0
                } ).IsValid( 3 ) && !( region with
                {
                    Y = double.NaN
                } ).IsValid( 3 ) && !region.IsValid( 1 ) && !( region with
                {
                    SourceHash = "bad"
                } ).IsValid( 3 ) );
                var project = new ReviewProject
                {
                    PdfRegions = [ region ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    var loaded = await ReviewProject.LoadAsync( path ).ConfigureAwait( false );
                    Check( loaded.PdfRegions.Single() == region );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "PDF verification records exact change and source context and ignores only its display timestamp",
            async () =>
            {
                var proof = new PdfVerification( "change", new string( 'A', 64 ), 2, 10, 3, 15, 4, "a.xhtml", "b.xhtml", "anchor", null, DateTimeOffset.UtcNow );
                Check( proof.Matches( proof with
                {
                    RecordedAt = proof.RecordedAt.AddHours( 1 )
                } ) );
                Check( !proof.Matches( proof with
                {
                    AfterStart = 16
                } ) && !proof.Matches( proof with
                {
                    MappingSignature = "new anchor"
                } ) && !proof.Matches( proof with
                {
                    SourceHash = new string( 'B', 64 )
                } ) && !proof.Matches( proof with
                {
                    Fingerprint = "edited"
                } ) && !proof.Matches( proof with
                {
                    Scope = TextScope.Footnotes
                } ) );
                var project = new ReviewProject
                {
                    PdfVerifications = [ proof ]
                };
                var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
                try
                {
                    await project.SaveAsync( path ).ConfigureAwait( false );
                    Check( ( await ReviewProject.LoadAsync( path ).ConfigureAwait( false ) ).PdfVerifications.Single() == proof );
                }
                finally
                {
                    File.Delete( path );
                }
            } ).ConfigureAwait( false );
        await Test( "PDF scans rectangles verifications anchors offset and comparison options change only through the session and each edit advances its version",
            () =>
            {
                var hash = new string( 'A', 64 );
                var proof = new PdfVerification( "change", hash, 2, 10, 3, 15, 4, "a.xhtml", "b.xhtml", "anchor", null, DateTimeOffset.UtcNow );
                var session = new EditingSession( new ReviewProject
                {
                    PdfVerifications = [ proof ],
                    PdfRegions = [ PdfReferenceRegion.Default( hash, 2 ) ]
                } );
                var version = session.ChangeVersion;
                session.SetPdfRegion( PdfReferenceRegion.Default( hash, 2 ) with
                {
                    X = .3
                } );
                Check( session.Project.PdfRegions.Single().X == .3 && session.ChangeVersion == version + 1 && session.Dirty );
                Check( !session.ClearPdfRegion( hash, 3 ) && session.ChangeVersion == version + 1 );
                Check( session.ClearPdfRegion( hash, 2 ) && session.Project.PdfRegions.Count == 0 && session.ChangeVersion == version + 2 );
                var relocated = proof with
                {
                    Fingerprint = "edited",
                    Page = 3
                };
                session.RecordPdfVerification( relocated );
                Check( session.Project.PdfVerifications.Single() == relocated && session.ChangeVersion == version + 3 );
                Check( !session.ClearPdfVerification( "change" ) && session.ClearPdfVerification( "edited" ) && session.Project.PdfVerifications.Count == 0 && session.ChangeVersion == version + 4 );
                var marker = new PageMarker( "book.xhtml#p7", "7", "book.xhtml", 0, 0 );
                session.CalibratePdfPage( marker, 9 );
                Check( session.Project.PageMapping.Anchors.Single() == new PageCalibration( marker.Key, 9 ) && session.ChangeVersion == version + 5 );
                Check( session.RemovePdfAnchors( marker.Key ) && !session.RemovePdfAnchors( marker.Key ) && !session.ResetPdfAnchors() && session.ChangeVersion == version + 6 );
                Check( session.SetPdfPageOffset( 2 ) && !session.SetPdfPageOffset( 2 ) && session.Project.PageMapping.Offset == 2 && session.ChangeVersion == version + 7 );
                Check( !session.ChangeComparisonOptions( session.Project.Options ) && session.ChangeVersion == version + 7 );
                Check( session.ChangeComparisonOptions( session.Project.Options with
                {
                    Scope = TextScope.Footnotes
                } ) && session.Project.Options.Scope == TextScope.Footnotes && session.ChangeVersion == version + 8 );
                session.SetPdfRegion( PdfReferenceRegion.Default( hash, 1 ) );
                session.RecordPdfVerification( proof );
                session.CalibratePdfPage( marker, 4 );
                session.ShowPdfPage( 5 );
                version = session.ChangeVersion;
                session.ReplacePdf( [ 1, 2 ], "kept.pdf", 3, preserveAlignment: true, markChanged: false );
                Check( session.Project is { PdfPage: 3, PdfName: "kept.pdf", PdfRegions.Count: 1, PdfVerifications.Count: 1 } && session.ChangeVersion == version );
                session.ReplacePdf( [ 3 ], "new.pdf", 9, preserveAlignment: false );
                Check( session.Project.PdfRegions.Count == 0 && session.Project.PdfVerifications.Count == 0 && session.Project.PageMapping is { Offset: 0, Anchors.Count: 0 } );
                Check( session.Project is { PdfPage: 1, PdfName: "new.pdf" } && session.Project.PdfContent.SequenceEqual( new byte[] { 3 } ) && session.ChangeVersion == version + 1 );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Introduced by 09ab2960 "Implement safe undoable XHTML source formatting" (no issue cited): source formatting
        // preserves mixed text, opaque XML sections and selection offsets.
        await Test( "Safe source formatting preserves mixed text opaque XML sections and selection offsets",
            () =>
            {
                const string source = "<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Format</title></head><body><p id='p' class='body'>A <em title='1 > 0' data-x='yes'>word</em> &amp; text.</p><!-- <fake a='1' b='2'> --><c:box id='box' data-a='x'><![CDATA[<fake a='1' b='2'>]]></c:box></body></html>";
                var result = SourceFormatting.FormatXhtml( source );
                Check( result.Edits.Count > 0 && result.Text.Contains( "\r\n  xmlns=" ) );
                var word = source.IndexOf( "word", StringComparison.Ordinal );
                Check( result.Text.Substring( result.MapOffset( word ), 4 ) == "word" );
                var attribute = source.IndexOf( "1 > 0", StringComparison.Ordinal );
                Check( result.Text.Substring( result.MapOffset( attribute ), 5 ) == "1 > 0" );
                Check( result.Text.Contains( "<!-- <fake a='1' b='2'> -->" ) && result.Text.Contains( "<![CDATA[<fake a='1' b='2'>]]>" ) );
                Check( SourceFormatting.FormatXhtml( result.Text ).Edits.Count == 0 );
                try
                {
                    SourceFormatting.FormatXhtml( "<html" );
                    throw new CheckFailedException( "Formatted invalid source" );
                }
                catch ( System.Xml.XmlException )
                {
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        await Test( "Configured source formatting preserves whitespace-sensitive XHTML and CSS tokens",
            () =>
            {
                const string prose = "<p>Do not change whitespace in this paragraph because its author style inherits a whitespace-sensitive mode.</p>";
                const string xhtml = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>body { white-space: pre-wrap; }</style></head>"
                                     + "<body>" + prose + "</body></html>";
                var options = new SourceLineFormat( 48, 3 );
                Check( SourceFormatting.FormatLongXhtml( xhtml, 0, xhtml.Length, options ).Text.Contains( prose, StringComparison.Ordinal ) );

                const string url = "url('images/some-long-source-image-name;raw.png')";
                const string css = ".demo{background-image:" + url + ";color:red;outline:0;opacity:1}";
                var formatted = SourceFormatting.FormatLongCss( css, options );
                Check( formatted.Text.Contains( url, StringComparison.Ordinal ) && formatted.Text.Contains( "\n   color:red", StringComparison.Ordinal ) );
                Check( SourceFormatting.FormatLongCss( formatted.Text, options ).Edits.Count == 0 );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Issue #351 (context decision matrix), introduced by 34e72858: Enter and Shift-Enter in headings, links, lists, quotes,
        // definition lists, table cells, containers, captions and pre keep the local XHTML structure and whitespace. Issue #500
        // (TD-53): its unchanged cases run through DesignBreakTest, which it shares with the selection test after it.
        await DesignBreakTest( "Contextual Design breaks preserve local XHTML structure and whitespace",
            [
                ( "<h2 id='a'>|Text</h2>", false, "<p></p><h2 id='a'>Text</h2>" ),
                ( "<h2 id='a'>Text|</h2>", false, "<h2 id='a'>Text</h2><p></p>" ),
                ( "<h2 id='a'>Te|xt</h2>", false, "<h2 id='a'>Te</h2><h2 >xt</h2>" ),
                ( "<p><a href='#x'>Te|xt</a></p>", false, "<p><a href='#x'>Te</a></p><p><a href='#x'>xt</a></p>" ),
                ( "<p><a href='#x'>Text|</a> tail</p>", true, "<p><a href='#x'>Text</a><br/> tail</p>" ),
                ( "<ol><li>One|Two</li></ol>", false, "<ol><li>One</li><li>Two</li></ol>" ),
                ( "<ul><li><p>One|Two</p><ul><li>Nested</li></ul></li></ul>", false,
                "<ul><li><p>One</p></li><li><p>Two</p><ul><li>Nested</li></ul></li></ul>" ),
                ( "<ul><li>First</li><li>|</li></ul>", false, "<ul><li>First</li></ul><p></p>" ),
                ( "<blockquote><p>First</p><p>|</p></blockquote>", false, "<blockquote><p>First</p></blockquote><p></p>" ),
                ( "<dl><dt>Term|</dt></dl>", false, "<dl><dt>Term</dt><dd></dd></dl>" ),
                ( "<table><tbody><tr><td>A|B</td></tr></tbody></table>", false, "<table><tbody><tr><td><p>A</p><p>B</p></td></tr></tbody></table>" ),
                ( "<div>A|B</div>", false, "<div><p>A</p><p>B</p></div>" ),
                ( "<figure><figcaption>A|B</figcaption></figure>", false, "<figure><figcaption>A<br/>B</figcaption></figure>" ),
                ( "<pre> A|B</pre>", false, "<pre> A\nB</pre>" )
        ] ).ConfigureAwait( false );
        // Issue #351: Enter and Shift-Enter first delete a selection, across blocks through the range edit of #348, and then
        // break at the caret that remains. Issue #500 (TD-53): the break reads the source again after each deletion in a loop
        // instead of calling itself; this pins a selection inside one block and one across two blocks, in both directions, to
        // the results of the recursive version.
        await DesignBreakTest( "A Design break replaces a selection inside one block or across two blocks and leaves the caret after the break",
            [
                ( "<p id='a'>Alpha [Beta ]Gamma</p>", false, "<p id='a'>Alpha </p><p >Gamma</p>" ),
                ( "<p id='a'>Alpha [Beta] Gamma</p>", true, "<p id='a'>Alpha <br/> Gamma</p>" ),
                ( "<p id='a'>One [two</p><p id='b'>three] four</p>", false, "<p id='a'>One </p><p ><span id='b'></span> four</p>" )
        ] ).ConfigureAwait( false );
        // Introduced by 3678ce7f "Preview opt-in HTML cleanup before editing source drafts" (no issue cited): cleanup
        // previews list the exact opt-in source edits and change neither text nor foreign markup.
        await Test( "Cleanup previews enumerate exact opt-in source edits without changing text or foreign markup",
            () =>
            {
                const string source = "<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Clean</title></head><body><p class='  '>Čć <b class='x x y'>bold <i>italic</i></b> &amp; text.</p><c:b class='x x'>foreign</c:b><!-- <b class='x x'> --> <![CDATA[<b>raw</b>]]></body></html>";
                var none = SourceCleanup.Preview( source, new( false ) );
                Check( none is { After: source, Changes.Count: 0 } );
                var empty = SourceCleanup.Preview( source, new() );
                Check( empty.Changes.Count == 1 && !empty.After.Contains( "class='  '" ) && empty.After.Contains( "<b class='x x y'>" ) );
                var all = SourceCleanup.Preview( source, new( true, true, true ) );
                Check( all.Changes.Count == 6 && all.After.Contains( "<strong class='x y'>bold <em>italic</em></strong>" ) );
                Check( all.After.Contains( "<c:b class='x x'>foreign</c:b>" ) && all.After.Contains( "<!-- <b class='x x'> -->" ) && all.After.Contains( "<![CDATA[<b>raw</b>]]>" ) );
                var word = source.IndexOf( "italic", StringComparison.Ordinal );
                Check( all.After.Substring( all.MapOffset( word ), 6 ) == "italic" );
                Check( SourceCleanup.Preview( all.After, new( true, true, true ) ).Changes.Count == 0 );
                const string namespaced = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:b id='x'>Č</h:b></h:body></h:html>";
                Check( SourceCleanup.Preview( namespaced, new( false, false, true ) ).After.Contains( "<h:strong id='x'>Č</h:strong>" ) );
                try
                {
                    SourceCleanup.Preview( "<html", new() );
                    throw new CheckFailedException( "Cleaned malformed source" );
                }
                catch ( System.Xml.XmlException )
                {
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
        // Introduced by 464488f1 "Add conservative source wrap unwrap and rename commands" (no issue cited): structural
        // source commands preserve ranges, identities and Unicode and reject unsafe boundaries.
        await Test( "Source structural commands preserve ranges identities Unicode and reject unsafe boundaries",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Structure</title></head><body><p id='p'>Čć word <em id='mark' title='1 > 0'>nested</em> tail.</p><p>Second</p><c:box>foreign</c:box></body></html>";
                var start = source.IndexOf( "word", StringComparison.Ordinal );
                var end = source.IndexOf( " tail", StringComparison.Ordinal );
                var wrapped = SourceStructure.Wrap( source, end, start, "strong" );
                Check( wrapped.Text.Contains( "<strong>word <em id='mark' title='1 > 0'>nested</em></strong>" ) );
                Check( wrapped.Anchor > wrapped.Active && wrapped.Text[ wrapped.Active .. wrapped.Anchor ] == source[ start .. end ] );
                var unwrapped = SourceStructure.Unwrap( wrapped.Text, wrapped.Anchor, wrapped.Active );
                Check( unwrapped.Text == source && unwrapped.Anchor == end && unwrapped.Active == start );
                var nested = source.IndexOf( "nested", StringComparison.Ordinal );
                var renamed = SourceStructure.Rename( source, nested, nested + 6, "strong" );
                Check( renamed.Text.Contains( "<strong id='mark' title='1 > 0'>nested</strong>" ) && renamed.Text[ renamed.Anchor .. renamed.Active ] == "nested" );
                var paragraph = SourceStructure.Rename( source, start, start + 4, "h2" );
                Check( paragraph.Text.Contains( "<h2 id='p'>" ) && paragraph.Text.Contains( "</h2><p>Second" ) );
                RefusesEdit( () => SourceStructure.Unwrap( source, nested, nested ) );
                RefusesEdit( () => SourceStructure.Rename( source, start, start, "span" ) );
                RefusesEdit( () => SourceStructure.Wrap( source, source.IndexOf( "<p id=", StringComparison.Ordinal ), source.IndexOf( "<c:box>", StringComparison.Ordinal ), "span" ) );
                RefusesEdit( () => SourceStructure.Wrap( source, source.IndexOf( "id='p'", StringComparison.Ordinal ) + 4, start, "em" ) );
                RefusesEdit( () => SourceStructure.Rename( source, source.IndexOf( "foreign", StringComparison.Ordinal ), source.IndexOf( "foreign", StringComparison.Ordinal ), "span" ) );
                var title = source.IndexOf( "Structure", StringComparison.Ordinal );
                RefusesEdit( () => SourceStructure.Wrap( source, title, title + 9, "em" ) );
                const string restricted = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><style>text</style><ul> </ul></body></html>";
                var raw = restricted.IndexOf( "text", StringComparison.Ordinal );
                RefusesEdit( () => SourceStructure.Wrap( restricted, raw, raw + 4, "span" ) );
                var space = restricted.IndexOf( "<ul>", StringComparison.Ordinal ) + 4;
                RefusesEdit( () => SourceStructure.Wrap( restricted, space, space + 1, "span" ) );
                var unicode = source.Replace( "Čć", "😀" );
                var split = unicode.IndexOf( "😀", StringComparison.Ordinal ) + 1;
                RefusesEdit( () => SourceStructure.Wrap( unicode, split, split + 1, "em" ) );
                const string prefixed = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'>\r<h:head/><h:body><h:em>word</h:em></h:body></h:html>";
                var caret = prefixed.IndexOf( "word", StringComparison.Ordinal );
                Check( SourceStructure.Rename( prefixed, caret, caret, "strong" ).Text.Contains( "<h:strong>word</h:strong>" ) );
                return Task.CompletedTask;

                void RefusesEdit( Action action )
                {
                    try
                    {
                        action();
                        throw new CheckFailedException( "Unsafe structural command accepted" );
                    }
                    catch ( InvalidDataException )
                    {
                    }
                    catch ( System.Xml.XmlException )
                    {
                    }
                }
            } ).ConfigureAwait( false );
        // Issue #150 (CODE-03): completion offers valid elements, attributes, classes, IDs and resources from the
        // active EPUB; this protects the profile context, namespaces and exact replacement ranges.
        await Test( "XHTML completion uses local profile context classes IDs resources namespaces and exact ranges",
            async () =>
            {
                var profile = new ValidationProfile();
                var book = await Html( "<p class='book-class' id='other'>Book</p>" ).ConfigureAwait( false );
                book.Resources[ "styles/site.css" ] = [ .. Encoding.UTF8.GetBytes( ".style-only { color: red; background: url('image.svg'); } /* .ghost {} */ @media screen { [title='.fake'] .nested { color: blue; } }" ) ];
                var catalog = SourceCompletionCatalog.Capture( book, profile, "Text/chapter.xhtml" ) with
                {
                    Paths = [ "Text/chapter.xhtml", "Images/cover & page.png", "Text/notes.xhtml" ],
                    Targets = [ new( "Text/notes.xhtml", "note-č" ) ]
                };
                const string header = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head/><body>";
                Check( At( "<ul><|>" )!.Entries.Select( e => e.Text ).SequenceEqual( new[] { "li" } ) );
                Check( At( "<p><st|rong>" )!.Entries.Single().Text == "strong" );
                var range = At( "<p><st|rong>" )!;
                Check( range.End - range.Start == 6 );
                Check( At( "<p></|>" )!.Entries.Single().Text == "p" );
                Check( At( "<p id='p' cl|ass='x'>" )!.Entries.Single().Text == "class" );
                Check( !At( "<p id='p' |>" )!.Entries.Any( e => e.Text == "id" ) );
                Check( At( "<p class='bo|'>" )!.Entries.Any( e => e.Text == "book-class" ) );
                Check( At( "<p class='body-text style-|'>" )!.Entries.Single().Text == "style-only" );
                Check( !At( "<p class='|'>" )!.Entries.Any( e => e.Text is "svg" or "ghost" or "fake" ) );
                Check( At( "<p class='nested|'>" )!.Entries.Single().Text == "nested" );
                Check( At( "<p id='here'>Text</p><a href='#he|'>" )!.Entries.Single().Text == "#here" );
                Check( At( "<a href='notes|'>" )!.Entries.Any( e => e.Text == "notes.xhtml#note-%C4%8D" ) );
                Check( At( "<img src='../Images/co|'/>" )!.Entries.Single().Text == "../Images/cover%20%26%20page.png" );
                Check( At( "<p id='item'/><p id='item|'>" )!.Entries.All( e => e.Text != "item" ) );
                Check( At( "<p id='label'/><p aria-labelledby='la|'>" )!.Entries.Single().Text == "label" );
                Check( At( "<!-- <p cl| -->" ) is null && At( "<![CDATA[<p cl|]]>" ) is null && At( "<p>Plain |text" ) is null && At( "<p onclick='|'>" ) is null );
                Check( At( "<p xmlns:c='urn:custom'><c:box cl|>" ) is null );
                const string qualified = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:st";
                Check( SourceCompletion.Suggest( catalog, qualified, "Text/chapter.xhtml", qualified.Length )!.Entries.Single().Text == "h:strong" );
                var many = catalog with
                {
                    Classes = Enumerable.Range( 0, 250 ).Select( i => "class-" + i ).ToArray()
                };
                const string large = header + "<p class='class-";
                // Typing offers completion only where a tag, closing tag, attribute name or value starts.
                foreach ( var offered in new[]
                         {
                             "<p>text <", "<p>text </", "<p ", "<p class=\"", "<p class='a ", "<p id='x'\n"
                         } )
                {
                    Check( SourceCompletion.TypingOffersCompletion( offered ), "Typing does not offer completion after: " + offered );
                }

                foreach ( var silent in new[]
                         {
                             "", "<p>prose ", "<p>a / b/", "<!-- note ", "<!-- <", "<?xml ", "<!DOCTYPE ", "<p>quote \"", "<p class=", "<p>x</p>\n", "< "
                         } )
                {
                    Check( !SourceCompletion.TypingOffersCompletion( silent ), "Typing offers completion after: " + silent );
                }

                var bounded = SourceCompletion.Suggest( many, large, "Text/chapter.xhtml", large.Length )!;
                Check( bounded is { Total: 250, Entries.Count: 200 } );
                return;

                SourceCompletionResult? At( string fragment )
                {
                    var mark = fragment.IndexOf( '|' );
                    var source = header + fragment.Replace( "|", "" );
                    return SourceCompletion.Suggest( catalog, source, "Text/chapter.xhtml", header.Length + mark );
                }
            } ).ConfigureAwait( false );
        await Test( "CSS completion offers properties, keywords, custom properties, at-rules, selectors and local resources in stylesheets, style elements and style attributes",
            async () =>
            {
                var page = new SourceCompletionCatalog( Elements: [ "p", "blockquote", "span" ],
                    Attributes: [ "class", "id" ],
                    Classes: [ "book-class", "lead" ],
                    Paths: [ "Text/chapter.xhtml", "styles/site.css", "Images/cover.png", "Fonts/serif.otf" ],
                    Targets: [ new( "Text/notes.xhtml", "note-1" ) ],
                    Styles: [ ":root { --ink: #111; --paper-tone: white; } p { color: var(--ink); }" ] );
                var sheet = page with
                {
                    Stylesheet = true
                };
                await Task.CompletedTask.ConfigureAwait( false );

                // Property names replace exactly the word at the caret, and custom properties are offered beside them.
                Check( Css( "p { text-al|ign: left }" )!.SequenceEqual( [ "4", "14", "text-align" ] ), "A property name is not completed over its exact word" );
                Check( Css( "p { color: red; --|" )!.Skip( 2 ).SequenceEqual( [ "--ink", "--paper-tone" ] ), "Custom properties are not offered as property names" );
                Check( Css( "p { | }" )!.Length - 2 == CssVocabulary.Properties.Length + 2 );

                // Values: the property's keywords and the global ones; unknown properties and free text offer nothing.
                Check( Css( "p { text-align: j| }" )!.Skip( 2 ).SequenceEqual( [ "justify" ] ) && Css( "p { TEXT-ALIGN : | }" )!.Contains( "center" ) && Css( "p { break-before: i| }" )!.Skip( 2 ).SequenceEqual( [ "inherit", "initial" ] ) );
                Check( Css( "p { text-indent: | }" ) is null && Css( "p { content: 'te|xt' }" ) is null && Css( "p { color: red } /* te| */" ) is null );
                Check( Css( "p { color: var(--|) }" )!.Skip( 2 ).SequenceEqual( [ "--ink", "--paper-tone" ] ) && Css( "p { margin: calc( 1em + var( --p| ) ) }" )!.Skip( 2 ).SequenceEqual( [ "--paper-tone" ] ) );

                // url() offers local resources relative to the stylesheet, inside or outside quotes, never the stylesheet itself.
                Check( Css( "@font-face { src: url(../F|) }" )!.SequenceEqual( [ "22", "26", "../Fonts/serif.otf" ] ) && Css( "p { background: url('../Im|ages/x.png') }" )!.SequenceEqual( [ "21", "36", "../Images/cover.png" ] ) );

                // Selectors: at-rules, classes, IDs and elements outside declaration blocks, also inside @media.
                Check( Css( "@me|" )!.SequenceEqual( [ "0", "3", "@media" ] ) && Css( "p.l| { }" )!.Skip( 2 ).SequenceEqual( [ "lead" ] ) && Css( "#n| { }" )!.Skip( 2 ).SequenceEqual( [ "note-1" ] ) );
                Check( Css( "@media print { .bo| }" )!.Skip( 2 ).SequenceEqual( [ "book-class" ] ) && Css( "@media print { p { disp| } }" )!.Skip( 2 ).SequenceEqual( [ "display" ] ) && Css( "a:ho| { }" ) is null );
                Check( Css( "p { color: red } block|" )!.Skip( 2 ).SequenceEqual( [ "blockquote" ] ) );

                // The same grammar serves a style attribute (declarations only) and a style element in XHTML.
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><style>";
                Check( Css( head + "p { font-st| }</style></head><body/></html>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "font-style" ] ) );
                Check( Css( head + "</style></head><body><p style='font-style: it|'>x</p>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "italic" ] )
                       && Css( head + "</style></head><body><p style='disp|'>x</p>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "display" ] )
                       && Css( head + "</style></head><body><p cl|", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "class" ] ),
                    "A style attribute or the markup after a style element is not completed" );

                // Typing in a stylesheet offers completion for an at-rule, a property start and a value, not in selectors or comments.
                foreach ( var offered in new[]
                         {
                             "@", "p { d", "p { color: red; -", "p { color: ", "@media print { p { m"
                         } )
                {
                    Check( SourceCompletion.TypingOffersCompletion( offered, true ), "Typing CSS does not offer completion after: " + offered );
                }

                foreach ( var silent in new[]
                         {
                             "", "p", "p ", "p { color: r", "p { color: red } d", "/* @", "p { di", "p { margin: 0 "
                         } )
                {
                    Check( !SourceCompletion.TypingOffersCompletion( silent, true ), "Typing CSS offers completion after: " + silent );
                }

                return;

                string[]? Css( string css, SourceCompletionCatalog? catalog = null, string path = "styles/site.css" )
                {
                    var mark = css.IndexOf( '|' );
                    var result = SourceCompletion.Suggest( catalog ?? sheet, css.Replace( "|", "" ), path, mark );
                    return result is null ? null : [ result.Start.ToString( System.Globalization.CultureInfo.InvariantCulture ),
                        result.End.ToString( System.Globalization.CultureInfo.InvariantCulture ),
                        .. result.Entries.Select( entry => entry.Text ) ];
                }
            } ).ConfigureAwait( false );
        // Issue #154 (CODE-04): diagnostics identify the actual line, column and range; this protects CRLF, Unicode,
        // end-of-file and root ranges and clearing only once the text is valid.
        await Test( "Source diagnostics retain exact CRLF Unicode EOF and root ranges and clear only with valid text",
            async () =>
            {
                const string valid = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p>Valid</p></body></html>";
                var buffer = new SourceBuffer( BookSide.Revision, "chapter.xhtml", valid, false );
                const string bad = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body>\r\n<p>Čć 😀</wrong></body></html>";
                buffer.Update( bad );
                var error = buffer.Diagnostic!;
                Check( buffer.Error is not null && error.Line == 3 && bad.Substring( error.Offset, error.Length ) == "wrong" && buffer.ValidPreview == valid );
                Check( error.Column == error.Offset - bad.LastIndexOf( '\n', error.Offset ) && buffer.Draft == bad );
                buffer.Update( "<html xmlns='http://www.w3.org/1999/xhtml'>" );
                Check( buffer.Diagnostic is { Length: 0 } eof && eof.Offset == buffer.Draft.Length );
                buffer.Update( "<?xml version='1.0'?>\r\n<html><head/><body/></html>" );
                Check( buffer.Diagnostic is { Rule: "XHTML root", Line: 2, Column: 1 } root && buffer.Draft.Substring( root.Offset, root.Length ) == "<html>" );
                buffer.Discard();
                Check( buffer is { Draft: valid, Error: null, Diagnostic: null } );
                var book = await Book.LoadAsync( Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples/revision.epub" ) ) ).ConfigureAwait( false );
                book.Resources[ "book.xhtml" ] = [ .. Encoding.UTF8.GetBytes( bad ) ];
                var imported = await Book.LoadBytesAsync( book.Name, await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, imported );
                var baseline = session.Open( BookSide.Revision, "book.xhtml" );
                Check( baseline is { Modified: false, Diagnostic: not null } );
                baseline.Update( valid );
                Check( baseline.Diagnostic is null );
                baseline.Discard();
                Check( baseline is { Modified: false, Diagnostic: not null, Draft: bad } );
            } ).ConfigureAwait( false );
    }

    /// <summary>
    /// Registers a test that wraps each fragment in an XHTML document, breaks the document at the marks of the fragment and
    /// checks the broken source and a collapsed caret before its end. A '|' marks a caret; '[' and ']' mark a selection, which
    /// is broken from each end. Issue #500 (TD-53): it owns the checks that the contextual and the selection break tests repeated.
    /// </summary>
    private Task DesignBreakTest( string name, ( string Fragment, bool Soft, string Expected )[] cases ) => Test( name,
        () =>
    {
        const string begin = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contexts</title></head><body>";
        const string finish = "</body></html>";
        foreach ( var ( fragment, soft, expected ) in cases )
        {
            var ( clean, start, end ) = WithoutBreakMarks( begin + fragment + finish );
            ( int Anchor, int Active )[] directions = start == end ? [ ( start, end ) ] : [ ( start, end ), ( end, start ) ];
            foreach ( var ( anchor, active ) in directions )
            {
                var result = SourceParagraphKeys.Break( clean, anchor, active, soft );
                Check( result.Text == begin + expected + finish, result.Text );
                Check( result.Anchor == result.Active && result.Active < result.Text.Length, result.Text );
            }
        }
        return Task.CompletedTask;
    } );

    /// <summary>Removes the caret mark '|', or the selection marks '[' and ']', and returns the text with the marked range.</summary>
    private static ( string Text, int Start, int End ) WithoutBreakMarks( string marked )
    {
        var caret = marked.IndexOf( '|' );
        if ( caret >= 0 )
        {
            return ( marked.Remove( caret, 1 ), caret, caret );
        }

        var open = marked.IndexOf( '[' );
        var close = marked.IndexOf( ']' );
        return ( marked.Remove( close, 1 ).Remove( open, 1 ), open, close - 1 );
    }
}
