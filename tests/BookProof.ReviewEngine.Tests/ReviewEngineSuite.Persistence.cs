using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{

    // Issue #101 (SAVE-06): unchanged resources keep their bytes and legacy HTML encodings recover; edited standalone
    // HTML exports as UTF-8, and old main assets of a version one project cannot overwrite the edits. Issue #512
    // (TD-65): the manifest is rewritten through the asynchronous RewriteProjectJson fixture.
    [ Fact( DisplayName = "Edited standalone HTML exports UTF8 and old main assets cannot overwrite edits" ) ]
    public async Task EditedStandalone()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        const string original = "<html><head><meta charset='windows-1250'/></head><body><p>Old text.</p></body></html>";
        var bytes = Encoding.GetEncoding( 1250 ).GetBytes( original );
        var book = await Book.LoadBytesAsync( "legacy.html", bytes, ct: TestContext.Current.CancellationToken );
        var projection = DefaultProjection( book );
        TextEditor.Replace( projection, 0, 3, "Edited" );
        var edited = await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "legacy.html", edited, ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.Documents[ 0 ].Dom.Body!.TextContent.Contains( "Edited text." ) && Book.SourceEncodingName( edited ) == "utf-8" );
        await WithTemporaryProjectAsync( async path =>
        {
            await new ReviewProject
            {
                After = book
            }.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            await RewriteProjectJson( path, UseLegacyManifest, changeEntries: zip => AddEntry( zip, "after-assets/legacy.html", bytes ), token: TestContext.Current.CancellationToken );
            var restored = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.Contains( "Edited text.", restored.After!.Documents[ 0 ].Dom.Body!.TextContent );
            Assert.True( ( await restored.After.ExportBytesAsync( ct: TestContext.Current.CancellationToken ) ).SequenceEqual( edited ) );
        } );
    }

    [ Fact( DisplayName = "Resource catalog reports committed edited sizes and preserves standalone assets" ) ]
    public async Task ResourceCatalogChanges()
    {
        var book = await Html( "<p>Short</p>" );
        book.Resources[ "image.png" ] = [ 0xff, 0x80 ];
        book.Resources[ "font.woff2" ] = [ 0x80, 0xff ];
        book.Resources[ "main.css" ] = [ .. "p { color: blue; }"u8 ];
        var projection = DefaultProjection( book );
        TextEditor.Replace( projection, 0, 5, "Longer committed text" );
        var catalog = book.GetResourceCatalog();
        Assert.True( catalog.Single( r => r.IsContent ).ByteLength == Encoding.UTF8.GetByteCount( book.Documents[ 0 ].Serialize() ) );
        Assert.True( book.GetResource( book.Documents[ 0 ].Path ) == catalog.Single( resource => resource.IsContent ) );
        Assert.True( catalog.Single( r => r.Path == "image.png" ).Group == ResourceGroup.Images
            && catalog.Single( r => r.Path == "font.woff2" ).Group == ResourceGroup.Fonts
            && catalog.Single( r => r.Path == "main.css" ).Group == ResourceGroup.Styles );
    }
}
