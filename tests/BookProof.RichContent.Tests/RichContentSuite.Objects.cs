using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    // #646, #471 and #632. RichContent owns the link and image handlers. The editing state is reported before the
    // missing image context or image object, and the object refusal uses the current language (#477).
    [ Fact( DisplayName = "Link and image commands report the editing state before the image context and the selected object" ) ]
    public async Task ObjectCommandTargets()
    {
        var editing = "read-only";
        var context = "no image context";
        var image = false;
        var ( router, record, last ) = Recorder();
        new LinkCommands( () => editing ).Register( router, record( "link" ), record( "cross" ) );
        new ImageCommands( () => editing, () => context, () => image, key => "sr" + key ).Register( router, new( record( "image" ), record( "align" ), record( "remove" ) ) );
        string[] all = [ "insert-link", "insert-cross-reference", "insert-image", "image-align", "image-remove" ];
        Assert.True( all.All( id => router.Unavailable( id ) == editing ) );
        editing = null;
        Assert.True( router.Unavailable( "image-align" ) == context && router.Unavailable( "image-remove" ) == "srSelectMatchingDocumentObject" );
        Assert.True( await router.ExecuteAsync( "image-remove" ) == "srSelectMatchingDocumentObject" && last() is null );
        await AssertHandlerAsync( "insert-link", "link" );
        await AssertHandlerAsync( "insert-cross-reference", "cross" );
        await AssertHandlerAsync( "insert-image", "image" );
        context = null;
        image = true;
        await AssertHandlerAsync( "image-align", "align" );
        await AssertHandlerAsync( "image-remove", "remove" );
        return;

        async Task AssertHandlerAsync( string command, string expected )
        {
            Assert.Null( await router.ExecuteAsync( command ) );
            Assert.Equal( expected, last() );
        }
    }
}
