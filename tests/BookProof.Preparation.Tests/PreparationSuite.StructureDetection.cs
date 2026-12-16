using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Preparation.Tests;

internal sealed partial class PreparationSuite
{
    private const string StructureNamespaces = "xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' xmlns:svg='http://www.w3.org/2000/svg'";

    /// <summary>An XHTML content document with <paramref name="body"/>, after an optional DOCTYPE <paramref name="prologue"/>.</summary>
    private static string StructureXhtml( string body, string prologue = "" ) => $"{prologue}<html {StructureNamespaces}><head><title>T</title></head><body>{body}</body></html>";

    /// <summary>
    /// The book that the preview, output and draft checks share. Its spine lists a front matter document with two images and
    /// no heading before two chapters, against the alphabetical order of their paths. A navigation document and a document
    /// with a heading stay outside the spine.
    /// </summary>
    private static Task<Book> StructureFixture() => SpineBook( "structure.epub",
        [
            ( "front.xhtml", StructureXhtml( "<p>Front</p><img src='images/cover.jpg' alt=''/><img src='images/second.jpg' alt=''/>" ) ),
            ( "ch1.xhtml", StructureXhtml( "<h1 id='c1'>One</h1><hr class='scene'/><p class='start'>Begin</p><h2>Part</h2>" ) ),
            ( "ch2.xhtml", StructureXhtml( "<h1>Two</h1><p class='start'>Later</p>" ) )
        ],
        ( "extra.xhtml", StructureXhtml( "<h1>Outside the spine</h1>" ), null ),
        ( "nav.xhtml", StructureXhtml( "<nav epub:type='toc'><ol><li><a href='ch1.xhtml'>One</a></li><li><a href='ch2.xhtml'>Two</a></li></ol></nav>" ), "nav" ) );

    private static string Listed( IEnumerable<StructureMatch> matches ) =>
        string.Join( "; ", matches.Select( match => $"{match.Anchor.Path}#{match.Anchor.Fragment}:{match.Element}:{match.Excerpt}" ) );

    private async Task StructureDetectionChecks()
    {
        // Issue #453 (namespace-aware selectors): prefixed, calibre-style name() and plain element names select the XHTML,
        // EPUB and SVG elements they name, so a selector copied from calibre or from the V17 defaults finds its chapters.
        await Test( "Structure XPath selects elements through the h, html, epub and svg prefixes, calibre's name() tests and plain XHTML element names",
            () =>
            {
                ImmutableArray<StructureSource> sources = [ new( "text/a.xhtml", StructureXhtml( "<section epub:type='chapter'><h1 id='one' class='chapter'>One</h1><p>div and h1</p></section>"
                    + "<h2>Two</h2><svg:svg><svg:title>Figure</svg:title></svg:svg><p class='x'>Last</p>" ) ) ];

                Check( StructureXPath.Prefixes.SequenceEqual( [ "h", "html", "epub", "svg", "xlink" ] ), "The prefixes changed: " + string.Join( ",", StructureXPath.Prefixes ) );
                Check( Elements( "//h:h1 | //html:h2" ) == "h1,h2" && Elements( "//*[name()='h1' or name()='h2']" ) == "h1,h2" && Elements( "//*[@epub:type='chapter']" ) == "section"
                       && Elements( "//svg:svg/svg:title" ) == "svg:title" && Elements( "//h:p[@class='x']/@class/.." ) == "p",
                    "A prefixed or name() expression missed its elements" );

                // Plain element names are XHTML names, as in a browser; attributes, literals, functions, axes and operators stay as written.
                var plain = StructureXPath.Parse( "//h1 | //h2" );
                var attributes = StructureXPath.Parse( "//h1[@class='chapter'] | child::html/attribute::lang/.." );
                var operators = StructureXPath.Parse( "//p[contains(., 'div') and position() = 4 div 4]" );
                Check( plain.Effective == "//h:h1 | //h:h2" && attributes.Effective == "//h:h1[@class='chapter'] | child::h:html/attribute::lang/.."
                                                            && operators.Effective == "//h:p[contains(., 'div') and position() = 4 div 4]" && StructureXPath.Parse( "//*[name()='h1']" ).Effective == "//*[name()='h1']",
                    $"Plain names were not qualified exactly: {plain.Effective} | {attributes.Effective} | {operators.Effective}" );
                Check( Elements( plain.Expression ) == "h1,h2" && Elements( "//h1[@class='chapter']" ) == "h1" && Elements( operators.Expression ) == "p",
                    "A plain element name did not select its XHTML element" );
                Check( Elements( "//svg" ) == "" && Elements( "//svg:svg" ) == "svg:svg", "A plain name selected an element outside the XHTML namespace" );
                return Task.CompletedTask;

                string Elements( string expression ) => string.Join( ",", StructureDetection.Preview( sources, expression ).Matches.Select( match => match.Element ) );
            } );

        // Issue #453 (validate invalid XPath): an expression that cannot select elements is refused with a message that
        // names it, before any document is read, and an empty expression or "/" turns detection off instead of failing.
        await Test( "An invalid, value-returning, non-element, unsupported or too long XPath expression is refused with a localized message naming it",
            () =>
            {
                ImmutableArray<StructureSource> sources = [ new( "a.xhtml", StructureXhtml( "<p class='x'>Text</p>" ) ) ];
                Check( Refusal( () => StructureXPath.Parse( "//h:h1[" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotValid, "//h:h1[" )
                       && Refusal( () => StructureXPath.Parse( "//h:p]" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotValid, "//h:p]" )
                       && Refusal( () => StructureXPath.Parse( "//p[. = 'open" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotValid, "//p[. = 'open" ),
                    "A malformed expression was accepted" );
                Check( Refusal( () => StructureXPath.Parse( "count(//h:p)" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, "count(//h:p)" )
                       && Refusal( () => StructureXPath.Parse( "'chapter'" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, "'chapter'" )
                       && Refusal( () => StructureXPath.Parse( "//h:p = 'x'" ) ) == ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, "//h:p = 'x'" ),
                    "An expression that computes a number, text or truth value was accepted" );
                Check( Refusal( () => StructureXPath.Parse( "//foo:p" ) ) == ErrorText.Format( PreparationText.XPathPrefixNotDefined, "//foo:p", "foo", "h, html, epub, svg, xlink" )
                       && Refusal( () => StructureXPath.Parse( "//h1[re:test(., 'chapter', 'i')]" ) ) == ErrorText.Format( PreparationText.XPathFunctionNotSupported, "//h1[re:test(., 'chapter', 'i')]", "re:test" )
                       && Refusal( () => StructureXPath.Parse( "//p[upper-case(.) = 'A']" ) ) == ErrorText.Format( PreparationText.XPathFunctionNotSupported, "//p[upper-case(.) = 'A']", "upper-case" )
                       && Refusal( () => StructureXPath.Parse( "//p[@id = $id]" ) ) == ErrorText.Format( PreparationText.XPathVariablesNotSupported, "//p[@id = $id]", "$id" ),
                    "An undefined prefix, an extension function or a variable was accepted" );

                var longest = "//h:p" + new string( ' ', StructureXPath.MaximumLength - 5 );
                Check( StructureXPath.Parse( longest ) is { IsOff: false } && Refusal( () => StructureXPath.Parse( longest + " " ) ) == ErrorText.Format( PreparationText.XPathExpressionTooLong, StructureXPath.MaximumLength ),
                    "The expression length limit was not applied exactly" );
                Check( Refusal( () => StructureDetection.Preview( sources, "//h:p/text()" ) ) == ErrorText.Format( PreparationText.XPathSelectsNonElements, "//h:p/text()" )
                       && Refusal( () => StructureDetection.Preview( sources, "//p/@class" ) ) == ErrorText.Format( PreparationText.XPathSelectsNonElements, "//p/@class" )
                       && Refusal( () => StructureDetection.Detect( sources, new( "//p", ChapterMark.None, "", "//p/text()", false ) ) ) == ErrorText.Format( PreparationText.XPathSelectsNonElements, "//p/text()" ),
                    "An expression that selects text or attributes was accepted" );

                // "/" turns detection off as in calibre; nothing is read, so not even a broken document is reported.
                ImmutableArray<StructureSource> broken = [ new( "broken.xhtml", "<html" ) ];
                Check( new[] { "", "  ", " / " }.All( expression => StructureDetection.Preview( broken, expression ) is { Selector.IsOff: true, Total: 0, Documents.IsEmpty: true, Unreadable.IsEmpty: true } )
                       && StructureDetection.Detect( broken, new( "/", ChapterMark.Both, "", " ", false ) ) is { Marks.IsEmpty: true, Start: null, RemovedImage: null, Unreadable.IsEmpty: true },
                    "An expression that is off read the book or matched something" );
                return Task.CompletedTask;
            } );

        // #682, build 1397. ID uniqueness reads the document, while excerpts stop at the selected element.
        await Test( "A structure excerpt includes nested text and excludes markup and following siblings",
            () =>
            {
                var source = StructureXhtml( "<h1 id='a'>One <em>two</em><!-- hidden --> <![CDATA[three]]></h1><p id='a'>Four</p>" );
                var match = StructureDetection.Preview( [ new StructureSource( "chapter.xhtml", source ) ], "//h1" ).Matches.Single();
                Check( match.Excerpt == "One two three" );
                Check( match.Anchor.ElementId is null );
                return Task.CompletedTask;
            } );

        // Issue #453 (no external access): DTDs, entities and resolvers are never read, so a hostile content document cannot
        // pull a local file or a network resource into a preview or the output; the document is reported, not searched.
        await Test( "Structure detection never expands an external entity or loads a DTD, and reports the document it cannot read",
            async () =>
            {
                var secret = Path.Combine( Path.GetTempPath(), Path.GetRandomFileName() );
                await File.WriteAllTextAsync( secret, "<!ENTITY injected 'SECRET-453'>" );
                try
                {
                    var location = new Uri( secret ).AbsoluteUri;
                    ( string Path, string Source )[] spine =
                    [
                        ( "a.xhtml", StructureXhtml( "<h1>Safe</h1>", "<!DOCTYPE html>" ) ),
                        ( "general.xhtml", StructureXhtml( "<h1>&xxe;</h1>", $"<!DOCTYPE html [<!ENTITY xxe SYSTEM '{location}'>]>" ) ),
                        ( "parameter.xhtml", StructureXhtml( "<h1>Parameter</h1>", $"<!DOCTYPE html [<!ENTITY % remote SYSTEM '{location}'> %remote;]>" ) ),
                        ( "injected.xhtml", StructureXhtml( "<h1>&injected;</h1>", $"<!DOCTYPE html [<!ENTITY % remote SYSTEM '{location}'> %remote;]>" ) )
                    ];
                    var sources = StructureDetection.Capture( await SpineBook( "entities.epub", spine ) );
                    var preview = StructureDetection.Preview( sources, "//h1" );
                    var output = StructureDetection.Detect( sources, new( "//h1", ChapterMark.PageBreak, "", "", false ) );

                    static bool Reported( StructureDocumentProblem problem, string path ) => problem.Path == path && problem.Message.StartsWith(
                        PreparationText.XPathDocumentNotReadable[ .. PreparationText.XPathDocumentNotReadable.IndexOf( "{1}", StringComparison.Ordinal ) ].Replace( "{0}", path, StringComparison.Ordinal ), StringComparison.Ordinal );
                    Check( Listed( preview.Matches ) == "a.xhtml#/html/body[1]/h1[1]:h1:Safe; parameter.xhtml#/html/body[1]/h1[1]:h1:Parameter",
                        "The documents without entity references were not searched as written: " + Listed( preview.Matches ) );
                    Check( preview.Unreadable is [ var general, var injected ] && Reported( general, "general.xhtml" ) && Reported( injected, "injected.xhtml" )
                           && preview.Documents.Select( count => count.Path ).SequenceEqual( [ "a.xhtml", "parameter.xhtml" ] ),
                        "A document with an entity reference was searched or not reported: " + string.Join( " | ", preview.Unreadable ) );
                    Check( output.Chapters.Count() == 2 && output.Unreadable.Select( problem => problem.Path ).SequenceEqual( [ "general.xhtml", "injected.xhtml" ] ),
                        "Output detection read a document with an entity reference" );
                    Check( !$"{Listed( preview.Matches )} {string.Join( " ", preview.Unreadable )} {Listed( output.Marks.Select( mark => mark.Element ) )}".Contains( "SECRET-453", StringComparison.Ordinal ),
                        "The content of an external resource reached the results" );
                }
                finally
                {
                    File.Delete( secret );
                }
            } );

        // Issue #453 (stable anchors; source anchor preview): a match names its element by its unique ID, otherwise by its
        // element path, and shows its name, text and source position, so a preview row and an output mark point at the
        // same element every time the same source is read.
        await Test( "A structure match is anchored by its unique ID, otherwise by its element path, with its name, a bounded excerpt and its source position",
            () =>
            {
                var source = StructureXhtml( "\n<section><h1 id='intro'>  Увод \n\t у  <i>књигу</i> ćšžđ </h1></section>\n<div><p/></div><div><h1>Second</h1>"
                                             + "<h1 id='twice'>A</h1><h1 id='twice'>B</h1><h1 id='9bad'>C</h1></div>" );
                var matches = StructureDetection.Preview( [ new StructureSource( "OEBPS/ch1.xhtml", source ) ], "//h1" ).Matches;

                Check( matches.Select( match => ( match.Anchor.ElementId, match.Anchor.ElementPath ) ).SequenceEqual( [
                    ( "intro", "/html/body[1]/section[1]/h1[1]" ), ( null, "/html/body[1]/div[2]/h1[1]" ), ( null, "/html/body[1]/div[2]/h1[2]" ),
                    ( null, "/html/body[1]/div[2]/h1[3]" ), ( null, "/html/body[1]/div[2]/h1[4]" ) ] )
                       && matches.All( match => match.Anchor.Path == "OEBPS/ch1.xhtml" && match.Anchor.Fragment == ( match.Anchor.ElementId ?? match.Anchor.ElementPath ) ),
                    "An ID that is missing, repeated or not an XML name was used, or an element path is wrong: " + Listed( matches ) );
                // The heading's own text holds a line break, so the second heading starts on line 4.
                Check( matches[ 0 ] is { Element: "h1", Excerpt: "Увод у књигу ćšžđ", Line: 2 } && source[ matches[ 0 ].SourceOffset .. ].StartsWith( "<h1 id='intro'>", StringComparison.Ordinal )
                    && source[ matches[ 1 ].SourceOffset .. ].StartsWith( "<h1>Second", StringComparison.Ordinal ) && matches[ 1 ].Line == 4,
                    $"The name, excerpt or source position is wrong: {matches[ 0 ]} | {matches[ 1 ]}" );

                var anchors = Anchors( source );
                Check( Anchors( source ) == anchors && Anchors( source.Replace( "</body>", "<h2>After</h2></body>", StringComparison.Ordinal ) ) == anchors
                                                    && Anchors( source.Replace( "<body>", "<body><div>Before</div>", StringComparison.Ordinal ) ).StartsWith( "intro /html/body[1]/div[3]/h1[1] ", StringComparison.Ordinal ),
                    "Anchors changed between readings, after content that follows, or an ID anchor moved with its position: " + anchors );

                var excerpt = StructureDetection.Preview( [ new StructureSource( "long.xhtml", StructureXhtml( $"<h1>{new string( 'a', StructureMatch.ExcerptCharacters - 1 )}😀 and more</h1><h2>{new string( 'b', StructureMatch.ExcerptCharacters )}</h2>" ) ) ],
                    "//h1 | //h2" ).Matches;
                Check( excerpt[ 0 ].Excerpt == new string( 'a', StructureMatch.ExcerptCharacters - 1 ) + "…" && excerpt[ 1 ].Excerpt == new string( 'b', StructureMatch.ExcerptCharacters ),
                    "A long excerpt was not bounded at a whole character or a text at the limit was shortened" );
                return Task.CompletedTask;
                string Anchors( string text ) => string.Join( " ", StructureDetection.Preview( [ new StructureSource( "OEBPS/ch1.xhtml", text ) ], "//h1" ).Matches.Select( match => match.Anchor.Fragment ) );
            } );

        // Issue #453 (matched-element preview/count; bounded evaluator): matches come in spine order with the count of each
        // document, and named limits stop a broad expression; output detection refuses rather than drop a chapter.
        await Test( "A structure preview follows the spine, counts each document and stops at the per-document and book limits",
            async () =>
            {
                // The union names h2 first, but each document gives its matches in document order.
                var preview = StructureDetection.Preview( StructureDetection.Capture( await StructureFixture() ), "//h2 | //h1" );
                Check( preview.Matches.Select( match => match.Anchor.Path + ":" + match.Excerpt ).SequenceEqual( [ "ch1.xhtml:One", "ch1.xhtml:Part", "ch2.xhtml:Two" ] ) && preview.Total == 3
                    && preview.Documents.SequenceEqual( [ new StructureDocumentCount( "front.xhtml", 0, false ), new( "ch1.xhtml", 2, false ), new( "ch2.xhtml", 1, false ) ] )
                    && preview is { LimitReached: false, Unreadable.IsEmpty: true },
                    "The preview did not follow the spine, searched a document outside it or miscounted: " + Listed( preview.Matches ) );

                var crowded = StructureXhtml( string.Concat( Enumerable.Repeat( "<p/>", StructureDetection.MaximumMatchesPerDocument + 1 ) ) );
                var perDocument = StructureDetection.Preview( [ new StructureSource( "crowded.xhtml", crowded ), new( "next.xhtml", StructureXhtml( "<p/>" ) ) ], "//p" );
                Check( perDocument.Documents.SequenceEqual( [ new StructureDocumentCount( "crowded.xhtml", StructureDetection.MaximumMatchesPerDocument, true ), new( "next.xhtml", 1, false ) ] )
                       && perDocument is { LimitReached: true, Total: StructureDetection.MaximumMatchesPerDocument + 1 },
                    "The per-document limit did not stop at its value or stopped the following document" );

                var full = StructureXhtml( string.Concat( Enumerable.Repeat( "<p/>", StructureDetection.MaximumMatchesPerDocument ) ) );
                var documents = Enumerable.Range( 0, StructureDetection.MaximumMatches / StructureDetection.MaximumMatchesPerDocument + 2 ).Select( index => new StructureSource( $"d{index}.xhtml", full ) ).ToArray();
                var book20 = StructureDetection.Preview( documents, "//p" );
                Check( book20 is { Total: StructureDetection.MaximumMatches, LimitReached: true } && book20.Documents.Length == documents.Length - 1
                    && book20.Documents[ ^ 1 ] == new StructureDocumentCount( documents[ ^ 2 ].Path, 0, true ),
                    "The book limit did not stop the evaluation before the next document" );
                Check( Refusal( () => StructureDetection.Detect( [ new StructureSource( "crowded.xhtml", crowded ) ], new( "", ChapterMark.None, "//p", "", false ) ) )
                       == ErrorText.Format( PreparationText.XPathMatchLimitReached, "//p", StructureDetection.MaximumMatchesPerDocument, StructureDetection.MaximumMatches ),
                    "Output detection dropped marks instead of refusing an expression over the limit" );
            } );

        // Issue #453 (chapter markers None/Rule/Break/Both/Recto/Verso, start anchor, exact break parity, output detection
        // separate from canonical TOC): each policy gives exactly its rule and break, an element that is both a chapter and a
        // break gets one break of the chapter's side, and the book's own contents are not changed by detection.
        await Test( "Output chapter detection marks chapters by each policy, merges break elements with exact parity, finds the start and first image and keeps the book's contents",
            async () =>
            {
                var book = await StructureFixture();
                var contents = BookContents.Read( book );
                var navigation = book.GetResourceSource( "nav.xhtml" );
                var sources = StructureDetection.Capture( book );

                foreach ( var mark in Enum.GetValues<ChapterMark>() )
                {
                    var output = StructureDetection.Detect( sources, new( "//h1", mark, "//hr[@class='scene']", "//p[@class='start']", false ) );
                    var rule = mark is ChapterMark.Rule or ChapterMark.Both;
                    var chapterBreak = mark switch
                    {
                        ChapterMark.PageBreak or ChapterMark.Both => OutputBreak.Page,
                        ChapterMark.Recto => OutputBreak.Recto,
                        ChapterMark.Verso => OutputBreak.Verso,
                        _ => OutputBreak.None
                    };
                    Check( Marked( output ) == $"ch1.xhtml#c1:True:{rule}:{chapterBreak}; ch1.xhtml#/html/body[1]/hr[1]:False:False:Page; ch2.xhtml#/html/body[1]/h1[1]:True:{rule}:{chapterBreak}",
                        $"{mark} marked the output wrongly: {Marked( output )}" );
                    Check( output.Chapters.Count() == 2 && output is { Start: { Anchor: { Path: "ch1.xhtml", ElementId: null, ElementPath: "/html/body[1]/p[1]" }, Excerpt: "Begin" }, RemovedImage: null },
                        $"{mark} lost the start anchor or removed an image it was not asked to: {output.Start}" );
                }

                var merged = StructureDetection.Detect( sources, new( "//h1", ChapterMark.Recto, "//h1 | //hr", "", true ) );
                var plain = StructureDetection.Detect( sources, new( "//h1", ChapterMark.None, "//h1", "", false ) );
                Check( Marked( merged ) == "ch1.xhtml#c1:True:False:Recto; ch1.xhtml#/html/body[1]/hr[1]:False:False:Page; ch2.xhtml#/html/body[1]/h1[1]:True:False:Recto"
                       && Marked( plain ) == "ch1.xhtml#c1:True:False:Page; ch2.xhtml#/html/body[1]/h1[1]:True:False:Page" && merged.Start is null,
                    "An element that is both a chapter and a break did not get exactly one break of the chapter's side: " + Marked( merged ) );
                Check( merged.RemovedImage is { Source: "images/cover.jpg", Image: { Element: "img", Anchor: { Path: "front.xhtml", ElementPath: "/html/body[1]/img[1]" } } },
                    $"The first image of the book was not the one proposed for removal: {merged.RemovedImage}" );
                Check( BookContents.Read( book ).SequenceEqual( contents ) && book.GetResourceSource( "nav.xhtml" ) == navigation,
                    "Output chapter detection changed the book's own contents or navigation" );
                return;

                string Marked( OutputStructure output ) => string.Join( "; ",
                    output.Marks.Select( mark => $"{mark.Element.Anchor.Path}#{mark.Element.Anchor.Fragment}:{mark.Chapter}:{mark.Rule}:{mark.Break}" ) );
            } );

        // #682 and #453: the first result of a union follows document order, including a quoted predicate.
        await Test( "Structure start takes the first match of the validated selector without rewriting it",
            () =>
            {
                ImmutableArray<StructureSource> sources = [ new( "chapter.xhtml", StructureXhtml( "<h1>Title</h1><p id='later'>Later</p>" ) ) ];
                const string selector = "//p[@id='later'] | //h1";
                var result = StructureDetection.Detect( sources, new( "", ChapterMark.None, "", selector, false ) );
                Check( result.Start is { Element: "h1", Excerpt: "Title" } );
                return Task.CompletedTask;
            } );

        // Issue #453 (cancellable bounded evaluation): a cancelled preview or detection stops before the next document and
        // returns nothing partial, so a superseded preview cannot replace a newer one.
        await Test( "Structure detection stops before the next document when its evaluation is cancelled",
            () =>
            {
                ImmutableArray<StructureSource> sources = [ new( "a.xhtml", StructureXhtml( "<h1>A</h1>" ) ), new( "b.xhtml", StructureXhtml( "<h1>B</h1>" ) ) ];
                var options = new StructureDetectionOptions( "//h1", ChapterMark.PageBreak, "", "//h1", true );
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                Check( Cancelled( () => StructureDetection.Preview( sources, "//h1", cancelled.Token ) ) && Cancelled( () => StructureDetection.Detect( sources, options, cancelled.Token ) ),
                    "A cancelled evaluation read a document" );

                using var midway = new CancellationTokenSource();
                var requested = 0;

                Check( Cancelled( () => StructureDetection.Preview( CancelAfterFirst(), "//h1", midway.Token ) ) && requested == 2,
                    "Cancellation between documents did not stop the preview before the second document" );
                return Task.CompletedTask;

                IEnumerable<StructureSource> CancelAfterFirst()
                {
                    foreach ( var source in sources )
                    {
                        requested ++;
                        yield return source;
                        midway.Cancel();
                    }
                }
            } );

        // Issue #453 (source untouched; deterministic results): evaluation reads captured text only, so the book, its valid
        // and invalid drafts and their states stay byte-identical and the same input always gives the same result.
        await Test( "Structure detection leaves the book and its valid and invalid drafts unchanged and gives the same result every time",
            async () =>
            {
                var book = await StructureFixture();
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var valid = ReplaceRevisionDraftText( session, "ch1.xhtml", "</body>", "<h1>Draft only</h1></body>" );
                var invalid = ReplaceRevisionDraftText( session, "ch2.xhtml", "</body>", "<h1>Unclosed</body>" );
                var bytes = await book.ExportBytesAsync();
                var drafts = session.Buffers.Select( buffer => ( buffer.Path, buffer.Draft, buffer.ValidPreview, buffer.Error, buffer.Revision, buffer.Modified ) ).ToArray();
                var dirty = book.Documents.Select( document => document.Dirty ).ToArray();
                Check( valid.Error is null && invalid.Error is not null, "The fixture did not hold a valid and an invalid draft" );

                var options = new StructureDetectionOptions( "//h1", ChapterMark.Verso, "//h2", "//p", true );
                var first = StructureDetection.Detect( StructureDetection.Capture( book ), options );
                var second = StructureDetection.Detect( StructureDetection.Capture( book ), options );
                var preview = StructureDetection.Preview( StructureDetection.Capture( book ), "//h1 | //h2" );
                var again = StructureDetection.Preview( StructureDetection.Capture( book ), "//h1 | //h2" );
                Check( first.Marks.SequenceEqual( second.Marks ) && first.Start == second.Start && first.RemovedImage == second.RemovedImage && first.Marks.Length == 3
                       && preview.Matches.SequenceEqual( again.Matches ) && preview.Documents.SequenceEqual( again.Documents ),
                    "The same book gave different results" );
                Check( !Listed( preview.Matches ).Contains( "Draft only", StringComparison.Ordinal ) && !Listed( preview.Matches ).Contains( "Unclosed", StringComparison.Ordinal ),
                    "Detection read a draft instead of the committed revision" );
                // Issue #453 (Preserve V8.2 and canonical EPUB): the export is compared entry by entry, since every entry carries
                // the time it was written and two exports a clock tick apart differ only in those times; raw bytes made this check
                // fail intermittently although detection changed nothing.
                Check( await SameArchiveEntries( await book.ExportBytesAsync(), bytes ) && book.Documents.Select( document => document.Dirty ).SequenceEqual( dirty )
                    && session.Buffers.Select( buffer => ( buffer.Path, buffer.Draft, buffer.ValidPreview, buffer.Error, buffer.Revision, buffer.Modified ) ).SequenceEqual( drafts ),
                    "Detection changed the book or a draft" );
            } );
    }
}
