using System.Collections;
using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    [ Fact( DisplayName = "Every inspection rule resolves its composed caption from the domain catalog" ) ]
    public void InspectionMessages()
    {
        var rules = typeof( InspectionRow ).Assembly.GetType( "Vipl.BookProof.Core.InspectionRule", throwOnError: true )!;
        Assert.True( Enum.GetNames( rules ).All( rule => ErrorText.Resources.GetString( "InspectionRule" + rule, CultureInfo.InvariantCulture ) is { Length: > 0 } ) );
    }

    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): shared
    // markup policies keep distinct structural, Design projection and completion boundaries.
    [ Fact( DisplayName = "Shared markup policies retain distinct structural Design projection and completion boundaries" ) ]
    public void SharedMarkupPolicy()
    {
        Assert.True( HtmlGrammar.Paragraphs.SequenceEqual( new[]
        {
            "p", "h1", "h2", "h3", "h4", "h5", "h6"
        } ) );
        Assert.True( HtmlGrammar.Phrasing.Contains( HtmlTags.Anchor ) && !HtmlGrammar.EditableInline.Contains( HtmlTags.Anchor ) );
        Assert.True( HtmlGrammar.PhrasingParents.Contains( HtmlTags.Main ) && !HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Main ) );
        Assert.True( HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Div ) && !HtmlGrammar.DesignBlocks.Contains( HtmlTags.Div ) );
        Assert.True( HtmlGrammar.DesignBlocks.Contains( HtmlTags.TableCell ) && !HtmlGrammar.StyleBlocks.Contains( HtmlTags.TableCell ) );
        Assert.True( HtmlGrammar.ProjectionExcludedContainers.Contains( HtmlTags.Noscript )
            && !HtmlGrammar.DesignExcludedContainers.Contains( HtmlTags.Noscript ) );
        Assert.True( HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.TableCell )
            && !HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.Paragraph ) );
        Assert.True( HtmlGrammar.ResourceReferenceAttributes.SequenceEqual( new[] { "src", "href", "poster", "data" } ) );
        Assert.True( !HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Anchor ) && HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Emphasis ) );
        Assert.True( !HtmlGrammar.Phrasing.Contains( "SPAN" )
            && string.Equals( XmlNamespaces.Xhtml, "http://www.w3.org/1999/xhtml", StringComparison.Ordinal ) );
    }

    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): domain
    // errors come from neutral resources with culture fallback, valid templates and preserved parameters.
    [ Fact( DisplayName = "Domain errors use neutral resources with culture fallback valid templates and preserved parameters" ) ]
    public void LocalizedDomainErrors()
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
                SourceNavigation.AtLine( source, 999 );
                throw new CheckFailedException( "Invalid source line was accepted." );
            }
            catch ( InvalidDataException error )
            {
                Assert.True( error.Message == ErrorText.ChooseALineWithinTheCurrentSource );
            }

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "de-DE" );
            Assert.True( ErrorText.ChooseASupportedInlineWrapper == ErrorText.Resources.GetString( nameof( ErrorText.ChooseASupportedInlineWrapper ), CultureInfo.InvariantCulture ) );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
