using Vipl.BookProof.StyleEngine.Localization;
using CultureInfo = System.Globalization.CultureInfo;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite : StyleFixtureSuite
{
    // #677. Default labels follow the UI culture and custom names stay as entered.
    [ Fact ]
    public void LocalizeManagedStyleNames()
    {
        Assert.True( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ).Name == StyleEngineErrors.BodyTextStyle );
        Assert.True( BookStyles.Defaults.Single( style => style.Id == BookStyles.HeadingId( 2 ) ).Name == ErrorText.Format( StyleEngineErrors.HeadingStyle, 2 ) );
        var interfaceCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn-RS" );
            var body = BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId );
            Assert.True( body.Name == StyleEngineErrors.Resources.GetString( nameof( StyleEngineErrors.BodyTextStyle ), CultureInfo.InvariantCulture ) && BookStyles.DisplayName( body ) == StyleEngineErrors.BodyTextStyle && BookStyles.DisplayName( body ) != body.Name,
                "Default style names in the book depend on the interface language or are not shown translated" );
            var renamed = body with
            {
                Name = "Uvod"
            };
            Assert.True( BookStyles.DisplayName( renamed ) == renamed.Name, "A renamed default style lost its saved name" );
        }
        finally
        {
            CultureInfo.CurrentUICulture = interfaceCulture;
        }
    }

    // #677. Apply the same name length limit to imported and edited styles.
    [ Fact ]
    public void RejectLongStyleName()
    {
        var style = BookStyles.Defaults[ 0 ] with
        {
            Name = new string( 'n', 101 )
        };
        var error = Assert.Throws<InvalidDataException>( () => BookStyles.Validate( style ) );
        Assert.Contains( "100", error.Message, StringComparison.Ordinal );
    }

    [ JsonSerializable( typeof( string ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;
    // #667. These scenarios verify the state after two consecutive project edits have been undone.
    private static async Task UndoTwoEditsAsync( EditingSession session )
    {
        var token = TestContext.Current.CancellationToken;
        await session.UndoAsync( ct: token );
        await session.UndoAsync( ct: token );
    }

    private static TextProjection DefaultProjection( Book book ) =>
        TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
    // #13. Each resource draft needs a fresh revision without an undo checkpoint.
    private static async Task<( Book Book, EditingSession Session )> ResourceSessionAsync()
    {
        var book = await ResourceBook();
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        return ( book, session );
    }
}
