using System.Globalization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task MarkupAndErrors()
    {
        await Test( "Every inspection rule resolves its composed caption from the domain catalog",
            () =>
            {
                var rules = typeof( InspectionRow ).Assembly.GetType( "Vipl.BookProof.Core.InspectionRule", throwOnError: true )!;
                Check( Enum.GetNames( rules ).All( rule => ErrorText.Resources.GetString( "InspectionRule" + rule, CultureInfo.InvariantCulture ) is { Length: > 0 } ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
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

                using var map = new NavigationMap( NavigationInput.Capture( await StrayEndTagBook().ConfigureAwait( false ), [] ), NavigationInput.Capture( await StrayEndTagBook().ConfigureAwait( false ), [] ) );
                Check( map.Map( new( BookSide.Original, "book.xhtml", "after", 2 ), BookSide.Revision )?.Location is { Path: "book.xhtml", ElementId: "after", TextOffset: 2 },
                    "Navigation did not map across documents with an implied paragraph" );
                return;

                async Task<Book> StrayEndTagBook()
                {
                    var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                    await book.ReplaceDocumentSourceAsync( "book.xhtml", source ).ConfigureAwait( false );
                    return book;
                }
            } ).ConfigureAwait( false );
        // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): shared
        // markup policies keep distinct structural, Design projection and completion boundaries.
        await Test( "Shared markup policies retain distinct structural Design projection and completion boundaries",
            () =>
            {
                Check( HtmlGrammar.Paragraphs.SequenceEqual( new[]
                {
                    "p", "h1", "h2", "h3", "h4", "h5", "h6"
                } ) );
                Check( HtmlGrammar.Phrasing.Contains( HtmlTags.Anchor ) && !HtmlGrammar.EditableInline.Contains( HtmlTags.Anchor ) );
                Check( HtmlGrammar.PhrasingParents.Contains( HtmlTags.Main ) && !HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Main ) );
                Check( HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Div ) && !HtmlGrammar.DesignBlocks.Contains( HtmlTags.Div ) );
                Check( HtmlGrammar.DesignBlocks.Contains( HtmlTags.TableCell ) && !HtmlGrammar.StyleBlocks.Contains( HtmlTags.TableCell ) );
                Check( HtmlGrammar.ProjectionExcludedContainers.Contains( HtmlTags.Noscript ) && !HtmlGrammar.DesignExcludedContainers.Contains( HtmlTags.Noscript ) );
                Check( HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.TableCell ) && !HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.Paragraph ) );
                Check( HtmlGrammar.ResourceReferenceAttributes.SequenceEqual( new[] { "src", "href", "poster", "data" } ) );
                Check( !HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Anchor ) && HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Emphasis ) );
                Check( !HtmlGrammar.Phrasing.Contains( "SPAN" ) && XmlNamespaces.Xhtml == "http://www.w3.org/1999/xhtml" );
                try
                {
                    ( ( IList<string> ) SourceStructure.InlineTags )[ 0 ] = "script";
                    throw new CheckFailedException( "Shared element policies accepted mutation." );
                }
                catch ( NotSupportedException )
                {
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): domain
        // errors come from neutral resources with culture fallback, valid templates and preserved parameters.
        await Test( "Domain errors use neutral resources with culture fallback valid templates and preserved parameters",
            () =>
            {
                var previous = CultureInfo.CurrentUICulture;
                try
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
                    var resources = ErrorText.Resources.GetResourceSet( CultureInfo.CurrentUICulture, true, true )!;
                    foreach ( System.Collections.DictionaryEntry entry in resources )
                    {
                        if ( entry.Value is string text )
                        {
                            _ = CompositeFormat.Parse( text );
                        }
                    }
                    const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Text</p></body></html>";
                    try
                    {
                        SourceStructure.Wrap( source, 0, 0, "script" );
                        throw new CheckFailedException( "Unsupported structural tag was accepted." );
                    }
                    catch ( InvalidDataException error )
                    {
                        Check( error.Message == ErrorText.ChooseASupportedInlineWrapper );
                        Check( error.Message != ErrorText.Resources.GetString( nameof( ErrorText.ChooseASupportedInlineWrapper ), CultureInfo.InvariantCulture ) );
                    }
                    try
                    {
                        SourceNavigation.AtLine( source, 999 );
                        throw new CheckFailedException( "Invalid source line was accepted." );
                    }
                    catch ( InvalidDataException error )
                    {
                        Check( error.Message == ErrorText.ChooseALineWithinTheCurrentSource );
                    }
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "de-DE" );
                    Check( ErrorText.ChooseASupportedInlineWrapper == ErrorText.Resources.GetString( nameof( ErrorText.ChooseASupportedInlineWrapper ), CultureInfo.InvariantCulture ) );
                }
                finally
                {
                    CultureInfo.CurrentUICulture = previous;
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
    }
}
