using System.Globalization;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core;
using Vipl.BookProof.RichContent.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

public sealed partial class RichContentSuite
{
    // #646, #471 and #632. RichContent owns the five marker handlers. The scan marker reports the editing state
    // before the missing PDF, as the host did, and resolves that reason in the current language (#477).
    [ Fact( DisplayName = "Marker commands need a content position and the scan marker also needs a loaded PDF" ) ]
    public async Task MarkerPosition()
    {
        using var workspace = await WorkspaceAsync( "<p>Plain<span id='p6' role='doc-pagebreak' aria-label='6'/> text</p>" );
        var router = workspace.Router;
        const string scanPage = "page-from-pdf";
        string[] all = [ "insert-page", "page-auto-increment", scanPage, "insert-thematic-break", "insert-anchor" ];
        workspace.Select( "text" );
        await workspace.AssertReadOnlyAsync( all );
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
        Assert.Equal( RichContentText.Resources.GetString( nameof( RichContentText.PageFromPdfRequiresScan ), CultureInfo.CurrentUICulture ), await router.ExecuteAsync( scanPage ) );
        Assert.NotEqual( RichContentText.Resources.GetString( nameof( RichContentText.PageFromPdfRequiresScan ), CultureInfo.InvariantCulture ), router.Unavailable( scanPage ) );
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        Assert.All( all, id => Assert.True( id == scanPage || router.Unavailable( id ) is null ) );
        Assert.Empty( workspace.Shown() );

        workspace.Session = new( new ReviewProject
        {
            After = workspace.Book,
            PdfContent = [ 1 ]
        } );
        await AssertAsksAsync( workspace, "insert-page", "page 2" );
        await AssertAsksAsync( workspace, "page-auto-increment", "page 7" );
        await AssertAsksAsync( workspace, "insert-anchor", "anchor-1" );
        // A page of the scan with no printed label or with several refuses instead of inventing one.
        await AssertRefusesLabelsAsync( RichContentText.PdfPageHasNoPrintedLabel );
        workspace.Labels = [ "12", "xii" ];
        await AssertRefusesLabelsAsync( RichContentText.PdfPageLabelAmbiguous );
        workspace.Labels = [ "12" ];
        await AssertAsksAsync( workspace, scanPage, "page 12" );
        var expected = SourceBreaks.InsertThematicBreak( workspace.Buffer.Draft, workspace.Anchor, workspace.Active, TestContext.Current.CancellationToken );
        Assert.Null( await router.ExecuteAsync( "insert-thematic-break" ) );
        Assert.Equal( expected.Text, workspace.Buffer.Draft );
        Assert.Equal( [ RichContentText.ThematicBreakInserted ], workspace.Shown() );
        return;

        async Task AssertRefusesLabelsAsync( string message )
        {
            var refusal = await Assert.ThrowsAsync<BookOperationRefusedException>( () => router.ExecuteAsync( scanPage ) );
            Assert.Equal( ControlsText.Format( message, workspace.Session.Project.PdfPage ), refusal.Message );
            Assert.Empty( workspace.Shown() );
        }
    }
}
