using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.BookModel.Localization;
using System.Collections;
using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): domain
    // errors come from neutral resources with culture fallback, valid templates and preserved parameters.
    [ Fact( DisplayName = "Domain errors use neutral resources with culture fallback valid templates and preserved parameters" ) ]
    public void LocalizedDomainErrors()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
            var resources = BookModelErrors.Resources.GetResourceSet( CultureInfo.CurrentUICulture, true, true )!;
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
                Assert.True( error.Message == BookModelErrors.ChooseALineWithinTheCurrentSource );
            }

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "de-DE" );
            Assert.True( BlockEditingErrors.ChooseASupportedInlineWrapper == BlockEditingErrors.Resources.GetString( nameof( BlockEditingErrors.ChooseASupportedInlineWrapper ), CultureInfo.InvariantCulture ) );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
