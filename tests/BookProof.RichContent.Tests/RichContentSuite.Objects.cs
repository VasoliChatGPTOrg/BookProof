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
        Assert.True( await router.ExecuteAsync( "insert-link" ) is null && last() == "link" );
        Assert.True( await router.ExecuteAsync( "insert-cross-reference" ) is null && last() == "cross" );
        Assert.True( await router.ExecuteAsync( "insert-image" ) is null && last() == "image" );
        context = null;
        image = true;
        Assert.True( await router.ExecuteAsync( "image-align" ) is null && last() == "align" );
        Assert.True( await router.ExecuteAsync( "image-remove" ) is null && last() == "remove" );
    }
}
