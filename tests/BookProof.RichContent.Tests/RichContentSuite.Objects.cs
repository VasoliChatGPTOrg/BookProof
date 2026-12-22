using System.Globalization;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    private const string Figure = "<p>Plain text</p><figure><img src='cover.jpg' alt='Cover'/><figcaption>Harbour</figcaption></figure>";

    // #646, #471 and #632. RichContent owns the link and image handlers. The editing state is reported before the
    // missing image context or image object, and the object refusal uses the current language (#477).
    [ Fact( DisplayName = "Link and image commands report the editing state before the image context and the selected object" ) ]
    public async Task ObjectCommandTargets()
    {
        using var workspace = await WorkspaceAsync( Figure );
        var router = workspace.Router;
        workspace.Select( "Plain" );
        await workspace.AssertReadOnlyAsync( "insert-link", "insert-cross-reference", "insert-image", "image-align", "image-remove" );
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
        const string refusal = "Izaberite odgovarajući objekat u dokumentu.";
        Assert.Equal( refusal, router.Unavailable( "image-align" ) );
        Assert.Equal( refusal, await router.ExecuteAsync( "image-remove" ) );
        Assert.Empty( workspace.Shown() );
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        await AssertAsksAsync( workspace, "insert-image", "image" );
        await AssertAsksAsync( workspace, "insert-cross-reference", RichContentText.SelectLinkTextOrExistingAnchor );
        workspace.Select( "Plain", "text" );
        await AssertAsksAsync( workspace, "insert-link", "link" );
        await AssertAsksAsync( workspace, "insert-cross-reference", "cross-reference" );
        workspace.Select( "Harbour" );
        await AssertAsksAsync( workspace, "image-align", "image-alignment" );
        Assert.Equal( ControlsText.SelectMatchingDocumentObject, router.Unavailable( "image-remove" ) );
        workspace.Select( "<img" );
        await AssertAsksAsync( workspace, "image-align", "image-alignment" );
        await AssertAsksAsync( workspace, "image-remove", RichContentText.RemoveSelectedImageConfirmation );
    }

    // #646. A command that the user leaves after its dialog has asked and changed nothing.
    private static async Task AssertAsksAsync( CommandWorkspace workspace, string command, string expected )
    {
        var before = workspace.Buffer.Draft;
        Assert.Null( await workspace.Router.ExecuteAsync( command ) );
        Assert.Equal( [ expected ], workspace.Shown() );
        Assert.True( workspace.Buffer.Draft == before && !workspace.Session.CanUndo );
    }

    // #654 and #581. A confirmation belongs to the selection that opened it: a removal confirmed after the user has moved is reported
    // and leaves the book as it was. A confirmed one is a single edit of the book.
    [ Theory( DisplayName = "A removal asks first, refuses a confirmation for another place and is one edit of the book" ) ]
    [ InlineData( Figure, "<img", "image-remove", "StudioRemoveImageDialog", "cover.jpg" ) ]
    [ InlineData( Cells, "Alpha", "table-delete", "StudioDeleteTableDialog", "<table" ) ]
    [ InlineData( NoteMarkup, "4</a></p>", "footnote-remove", "StudioRemoveFootnoteDialog", "id='n1'" ) ]
    public async Task ConfirmedRemoval( string markup, string at, string command, string dialog, string removed )
    {
        using var workspace = await WorkspaceAsync( markup );
        var source = workspace.Buffer.Draft;
        workspace.Select( at );
        await workspace.Router.ExecuteAsync( command );
        var asked = Assert.Single( workspace.Shown() );
        workspace.Answer = name =>
        {
            Assert.Equal( dialog, name );
            workspace.Stays = false;
            return name;
        };
        await workspace.Router.ExecuteAsync( command );
        Assert.True( workspace.Shown() is [ var again, var stale ] && again == asked
            && ( stale == RichContentText.ImageEditContextChanged || stale == RichContentText.TableEditContextChanged || stale == RichContentText.FootnoteEditContextChanged ) );
        Assert.True( workspace.Buffer.Draft == source && !workspace.Session.CanUndo );
        workspace.Stays = true;
        workspace.Answer = name => name;
        await workspace.Router.ExecuteAsync( command );
        Assert.Equal( 2, workspace.Shown().Length );
        Assert.DoesNotContain( removed, workspace.Book.GetDocumentSource( Chapter ), StringComparison.Ordinal );
        await CheckOnlyEditUndoneAsync( workspace.Session, Chapter, source, TestContext.Current.CancellationToken );
    }
}
