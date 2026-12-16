using System.Collections;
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
            } );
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
                Check( !HtmlGrammar.Phrasing.Contains( "SPAN" ) && string.Equals( XmlNamespaces.Xhtml, "http://www.w3.org/1999/xhtml", StringComparison.Ordinal ) );
                try
                {
                    ( ( IList<string> ) SourceStructure.InlineTags )[ 0 ] = "script";
                    throw new CheckFailedException( "Shared element policies accepted mutation." );
                }
                catch ( NotSupportedException )
                {
                }
                return Task.CompletedTask;
            } );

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
                    foreach ( DictionaryEntry entry in resources )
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
            } );
    }
}
