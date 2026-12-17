using System.Globalization;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.References;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

/// <summary>Exercises both providers against scripted transports, including persisted records and credential isolation (#659, #385).</summary>
public sealed partial class ZoteroSuite : BookFixtureSuite
{
    // #667 routes the #521, #653 and #659 runtime checks to the owner of the packaged resources.
    [ Fact( DisplayName = "Zotero translates every interface template in both Serbian scripts" ) ]
    public async Task TranslatesSerbianCatalog()
    {
        await SerbianCatalogChecks.Verify( ZoteroUiText.Resources );
    }

    // #385 and #659: the provider package formats its own translated status without a Studio host.
    [ Fact( DisplayName = "Zotero reports the connected account in the selected Serbian script" ) ]
    public void DescribesConnectedAccount()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
            Assert.True( ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "Ana" ) == "Zotero veb API je povezan kao Ana." );
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            Assert.True( ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "Ana" ) == "Zotero веб API је повезан као Ana." );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
