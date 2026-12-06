using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task AttributeEditing()
    {
        await Test( "Attribute editing renames an ID with every link and ID reference to it, keeps IDs unique, refuses a referenced ID's removal and unpermitted attributes, and undoes as one step",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "a.xhtml",
                    "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1 id='top'>A</h1><p id='detail' class='body-text' title='Old'>Detail</p><p aria-describedby='detail'>See <a href='#detail'>it</a>.</p></body></html>" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var chapter = book.GetDocumentSource( "a.xhtml" );
                var navigation = book.GetDocumentSource( "nav.xhtml" );
                var caret = chapter.IndexOf( ">Detail<", StringComparison.Ordinal ) + 2;
                var target = ElementAttributes.Describe( "a.xhtml", chapter, caret, caret );
                Check( target.Element == "p" && target.Attributes.SequenceEqual( new ElementAttribute[]
                    {
                        new( "id", "detail" ), new( "class", "body-text" ), new( "title", "Old" )
                    } ),
                    "The selected element's attributes were not described as written" );

                foreach ( var ( desired, message ) in new ( ElementAttribute[], string )[]
                         {
                             ( [ new( "id", "top" ), new( "class", "body-text" ) ], ErrorText.Format( ErrorText.TheIDIsAlreadyUsedInThisDocument, "top" ) ),
                             ( [ new( "id", "two words" ) ], ErrorText.Format( ErrorText.TheIDIsNotValid, "two words" ) ),
                             ( [ new( "class", "body-text" ), new( "title", "Old" ) ], ErrorText.Format( ErrorText.TheIDIsStillReferenced, "detail", 3 ) ),
                             ( [ new( "id", "detail" ), new( "id", "again" ) ], ErrorText.Format( ErrorText.TheAttributeIsListedTwice, "id" ) ),
                             ( [ new( "id", "detail" ), new( "on click", "run()" ) ], ErrorText.Format( ErrorText.TheAttributeIsNotValidXml, "on click" ) )
                         } )
                {
                    var refusal = await AttributeEditRefusal( target, desired ).ConfigureAwait( false );
                    Check( refusal == message, $"Expected the refusal '{message}' but got '{refusal}'" );
                }

                Check( ( await AttributeEditRefusal( target, [ new( "id", "detail" ), new( "onclick", "run()" ) ] ).ConfigureAwait( false ) )?.Contains( "onclick", StringComparison.Ordinal ) == true,
                    "An unpermitted event handler attribute was written" );
                Check( await AttributeEditRefusal( target with
                {
                    Start = target.Start + 1
                }, [ new( "id", "details" ) ] ).ConfigureAwait( false ) == ErrorText.TheElementChangedBeforeItsAttributesWereApplied, "An attribute edit for a changed element was applied" );

                await session.EditElementAttributesAsync( target, [ new( "id", "details" ), new( "class", "body-text first-paragraph" ), new( "lang", "en" ) ] ).ConfigureAwait( false );
                var written = session.Project.After!.GetDocumentSource( "a.xhtml" );
                var linked = session.Project.After!.GetDocumentSource( "nav.xhtml" );
                Check( written.Contains( "<p id='details' class='body-text first-paragraph' lang=\"en\">Detail</p>", StringComparison.Ordinal )
                       && written.Contains( "<p aria-describedby='details'>See <a href='#details'>it</a>.</p>", StringComparison.Ordinal )
                       && linked.Contains( "href=\"a.xhtml#details\"", StringComparison.Ordinal ) && !linked.Contains( "a.xhtml#detail\"", StringComparison.Ordinal ) && session.Dirty,
                    "The attributes and the references to the renamed ID were not written: " + written );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == navigation, "Undo did not restore both documents" );
                return;

                async Task<string?> AttributeEditRefusal( AttributeTarget attempt, ElementAttribute[] desired )
                {
                    var version = session.ChangeVersion;
                    try
                    {
                        await session.EditElementAttributesAsync( attempt, [ .. desired ] ).ConfigureAwait( false );
                    }
                    catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
                    {
                        Check( session.ChangeVersion == version && session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == navigation,
                            "A refused attribute edit changed the book" );
                        return error.Message;
                    }

                    return null;
                }
            } ).ConfigureAwait( false );
    }

    private async Task DomStructure()
    {
        await Test( "The DOM outline lists the body elements with their depth, ID and classes, and finds an element's breadcrumb and children",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>T</title></head><body><section id='s' class='part main'><p>One <em>two</em></p><br/></section><p>Three</p></body></html>";
                var nodes = DomOutline.Read( source );
                Check( nodes.Select( node => ( node.Name, node.Depth ) ).SequenceEqual( new[]
                       {
                           ( "body", 0 ), ( "section", 1 ), ( "p", 2 ), ( "em", 3 ), ( "br", 2 ), ( "p", 1 )
                       } )
                       && nodes[ 1 ].Id == "s" && nodes[ 1 ].Classes == "part main",
                    "The outline did not list the body elements in document order" );
                Check( DomOutline.Breadcrumb( nodes, source.IndexOf( "two", StringComparison.Ordinal ) ).Select( node => node.Name ).SequenceEqual( new[] { "body", "section", "p", "em" } )
                       && DomOutline.Children( nodes, nodes[ 1 ] ).Select( node => node.Name ).SequenceEqual( new[] { "p", "br" } ),
                    "The breadcrumb or the children of an element were wrong" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
    }

    private async Task CssCascade()
    {
        // Issue #42 (EPUB-06): CSS inspection distinguishes specified and inherited values with their selector and source rule
        // location. Issue #498 (TD-51): a rule whose selector does not parse is skipped instead of failing the inspection.
        await Test( "CSS inspection shows the applied and overridden declarations with their selectors and lines, inline styles first, and inherited values with their ancestor, skipping a rule whose selector does not parse",
            async () =>
            {
                const string css = "body { font-family: serif; line-height: 1.5 }\np { font-size: 1em; margin-left: 0 }\np.first { font-size: 1.2em }\np:unknown(x) { font-size: 9em }";
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                book.Resources[ "style.css" ] = [ .. System.Text.Encoding.UTF8.GetBytes( css ) ];
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' href='style.css'/></head><body><p class='first' style='font-size: 2em'>Text</p></body></html>";
                using var model = new DesignDocument( source, book, "a.xhtml" );
                var paragraph = model.Blocks.Single();
                var properties = CssInspection.Inspect( model, paragraph, "a.xhtml" ).ToDictionary( property => property.Property );
                var size = properties[ "font-size" ];
                Check( size is { Specified: "2em", InheritedFrom: null, Computed.Length: > 0 }
                       && size.Declarations.Select( declaration => ( declaration.Selector, declaration.Applied, declaration.Origin ) ).SequenceEqual( new[]
                       {
                           ( "style", true, "a.xhtml" ), ( "p.first", false, "style.css" ), ( "p", false, "style.css" )
                       } )
                       && size.Declarations[ 1 ].Line == 3 && size.Declarations[ 1 ].Offset == css.IndexOf( "p.first", StringComparison.Ordinal ) && size.Declarations[ 2 ].Line == 2,
                    "The font size cascade was not explained: " + string.Join( "; ", size.Declarations ) );
                Check( properties[ "margin-left" ].Declarations.Single() is { Selector: "p", Applied: true, Line: 2 }, "A declaration from one rule was not shown as applied" );
                Check( properties[ "font-family" ] is { InheritedFrom: "body" } family && family.Declarations.All( declaration => declaration is { InheritedFrom: "body", Line: 1 } )
                    && properties[ "line-height" ].InheritedFrom == "body",
                    "Inherited values did not name their ancestor" );
            } ).ConfigureAwait( false );
    }

    private async Task RelativeCssUnits()
    {
        // Issue #213: relative CSS lengths terminated Design and the Style inspector; this protects their computation
        // against the nominal reading viewport in Design formatting, CSS inspection, paragraph values and the text
        // projection.
        await Test( "Viewport, font-relative and percentage lengths compute against the nominal reading viewport in Design formatting, CSS inspection, paragraph values and the text projection",
            async () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Units</title><style>h1 { min-height: 90vh; font-size: 2em; width: 50vw; margin-left: 1rem } p { margin-left: 5vw; text-indent: 2em; width: 50% }</style></head><body><h1>Title</h1><p>Body text</p></body></html>";
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "a.xhtml", source ).ConfigureAwait( false );
                using var model = new DesignDocument( source, book, "a.xhtml" );
                var heading = model.Blocks.Single( block => block.LocalName == "h1" );
                var formatting = DesignDocument.Formatting( heading );
                Check( formatting.GetValueOrDefault( "min-height" ) == "921.6px" && formatting.GetValueOrDefault( "font-size" ) == "32px"
                    && formatting.GetValueOrDefault( "width" ) == "640px" && formatting.GetValueOrDefault( "margin-left" ) == "16px",
                    "Relative heading lengths were not computed: " + string.Join( "; ", formatting.Where( pair => pair.Key is "min-height" or "font-size" or "width" or "margin-left" ) ) );
                var inspection = CssInspection.Inspect( model, heading, "a.xhtml" ).ToDictionary( property => property.Property );
                Check( inspection[ "min-height" ] is { Specified: "90vh", Computed: "921.6px" }, "CSS inspection did not compute the viewport height" );
                var paragraph = ParagraphFormatting.Read( model, null, model.Blocks.Count - 1 );
                Check( paragraph.Values[ CssProperties.MarginLeft ] == new SelectedCssValue( "64px", false ) && paragraph.Values[ CssProperties.TextIndent ] == new SelectedCssValue( "32px", false ),
                    "Paragraph values did not compute viewport and font-relative indents" );
                var projection = TextProjection.Build( book, new CompareOptions() );
                Check( projection.Text.Contains( "Title", StringComparison.Ordinal ) && projection.Text.Contains( "Body text", StringComparison.Ordinal ), "The projection lost text styled with relative lengths" );
            } ).ConfigureAwait( false );
    }

    private async Task ChangeLocations()
    {
        await Test( "A projected position names its document, its paragraph number there, the paragraph's source line and the page before it",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var projection = TextProjection.Build( book, new CompareOptions() );
                var position = projection.Text.IndexOf( "Numbers matter", StringComparison.Ordinal );
                var block = projection.BlockAt( position )!;
                var location = projection.LocationAt( position );
                Check( location is { Document: "book.xhtml", Line: 6, Page: "3", Paragraph: > 1 }
                       && location.Paragraph == block.Index - projection.Blocks.First( candidate => candidate.Document == "book.xhtml" ).Index + 1,
                    $"The location was {location}" );
            } ).ConfigureAwait( false );

        await Test( "Projected inline text uses its paragraph's current serialized line after a DOM edit",
            async () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Locations</title></head><body>\n<p id='target'>Before\n<em>Nested</em> after</p>\n</body></html>";
                var book = await Book.LoadBytesAsync( "locations.xhtml", System.Text.Encoding.UTF8.GetBytes( source ) ).ConfigureAwait( false );
                var document = book.Documents.Single();
                document.Edit( dom =>
                {
                    dom.Body!.InsertBefore( dom.CreateTextNode( "\n\n" ), dom.Body.FirstChild );
                    dom.GetElementById( "target" )!.SetAttribute( "title", "Edited" );
                } );
                var serialized = document.Serialize();
                var paragraph = serialized.IndexOf( "<p ", StringComparison.Ordinal );
                var expectedLine = serialized[ .. paragraph ].Count( character => character == '\n' ) + 1;
                var projection = TextProjection.Build( book, new CompareOptions() );
                var position = projection.Text.IndexOf( "Nested", StringComparison.Ordinal );
                Check( projection.LocationAt( position )?.Line == expectedLine, "Inline text did not use the current paragraph source line" );
                Check( System.Text.Encoding.UTF8.GetString( book.OriginalContent.AsSpan() ) == source, "Location indexing changed the original bytes" );
            } ).ConfigureAwait( false );
    }

    private async Task SourceComparisons()
    {
        await Test( "Source comparison lists only changed XHTML and CSS files, pairs documents by path and reading order, and numbers each side's lines",
            async () =>
            {
                const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body>\n<p>One</p>\n<p>Two</p>\n<p>Three</p>\n</body></html>";
                var before = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                var after = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                await before.ReplaceDocumentSourceAsync( "b.xhtml", chapter ).ConfigureAwait( false );
                await after.ReplaceDocumentSourceAsync( "b.xhtml", chapter.Replace( "<p>Two</p>", "<p>Two!</p>\n<p>Extra</p>", StringComparison.Ordinal ) ).ConfigureAwait( false );
                after.Resources[ "style.css" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "p { margin: 0 }" ) ];
                var files = SourceComparison.Compare( before, after );
                Check( files.Select( file => ( file.BeforePath, file.AfterPath ) ).SequenceEqual( new ( string?, string? )[] { ( "b.xhtml", "b.xhtml" ), ( null, "style.css" ) } ),
                    "Only the changed chapter and the added stylesheet should be listed: " + string.Join( ", ", files.Select( file => file.Path ) ) );
                Check( files[ 0 ].Lines.Select( line => ( line.Kind, line.BeforeLine, line.AfterLine ) ).SequenceEqual( new ( SourceLineKind, int?, int? )[]
                    {
                        ( SourceLineKind.Same, 1, 1 ),
                        ( SourceLineKind.Same, 2, 2 ),
                        ( SourceLineKind.Removed, 3, null ),
                        ( SourceLineKind.Added, null, 3 ),
                        ( SourceLineKind.Added, null, 4 ),
                        ( SourceLineKind.Same, 4, 5 ),
                        ( SourceLineKind.Same, 5, 6 )
                    } ) && files[ 0 ].Changes.SequenceEqual( new[] { 2 } ) && files[ 1 ].Lines.Single() is { Kind: SourceLineKind.Added, AfterLine: 1 },
                    "The lines were not aligned and numbered on each side" );

                var original = SourceComparison.Compare( await Sample( "original.html" ).ConfigureAwait( false ), await Sample( "revision.epub" ).ConfigureAwait( false ) );
                Check( original.Length > 0 && original[ 0 ] is { BeforePath: "original.html", AfterPath: "book.xhtml" }
                                           && original.All( file => file.Lines.Where( line => line.BeforeLine is not null ).Select( line => line.BeforeLine!.Value ).SequenceEqual( Enumerable.Range( 1, file.Lines.Count( line => line.BeforeLine is not null ) ) ) ),
                    "Documents with different names were not paired by reading order with consecutive line numbers" );
            } ).ConfigureAwait( false );
        // Issue #500 (TD-53): a file comparison keeps its lines and change positions in immutable arrays, whose own equality
        // compares array identity. The comparison compares and hashes them by content, so comparing the same books again gives
        // equal results, and one changed line makes a comparison differ.
        await Test( "Comparing the same sources again gives equal file comparisons, and a changed line makes them differ",
            async () =>
            {
                var before = await Sample( "original.html" ).ConfigureAwait( false );
                var after = await Sample( "revision.epub" ).ConfigureAwait( false );
                var first = SourceComparison.Compare( before, after );
                var second = SourceComparison.Compare( before, after );
                Check( first.Length > 0 && first.SequenceEqual( second ) && first.Select( comparison => comparison.GetHashCode() ).SequenceEqual( second.Select( comparison => comparison.GetHashCode() ) ),
                    "Comparing the same sources twice gave different results" );
                var file = first[ 0 ];
                var changedLine = file.Lines[ ^ 1 ] with
                {
                    Text = file.Lines[ ^ 1 ].Text + "!"
                };
                var edited = new SourceFileComparison( file.BeforePath, file.AfterPath, [ .. file.Lines.SkipLast( 1 ), changedLine ] );
                Check( file != edited, "A changed line left the comparison equal" );
            } ).ConfigureAwait( false );
    }
}
