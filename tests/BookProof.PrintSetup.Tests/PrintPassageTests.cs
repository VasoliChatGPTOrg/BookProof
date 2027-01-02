using System.Collections.Immutable;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.PrintModel;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

// Issue #757 ("Switch between Print and Publishing. Change margins, font, ruler units and page spread. Preserve the current passage,
// show updated pagination and verify the source EPUB remains unchanged"): the preview stands on the same text after each of them.
public sealed partial class PrintSetupTests
{
    private static readonly PrintPosition Opening = new( "a.xhtml", "a" );
    private static readonly PrintPosition Passage = new( "b.xhtml", "b" );

    // Without a position the sheets kept the number of their side, on which other pages stand after the change.
    [ AvaloniaTheory ]
    [ InlineData( PrintPreviewCommand.Pages, false ) ]
    [ InlineData( PrintPreviewCommand.Sheets, false ) ]
    [ InlineData( PrintPreviewCommand.Pages, true ) ]
    public async Task ThePassageStaysInChangedPages( PrintPreviewCommand surface, bool facing )
    {
        var host = await LongBookHostAsync();
        using var workspace = new PrintWorkspace( host );
        host.Render = _ => PrintWithOpening( 2 );
        workspace.QueuePrintPreview();
        await workspace.PrintPreviewTask;
        workspace.RunPrintPreviewCommand( surface );
        if ( facing )
        {
            workspace.RunPrintPreviewCommand( PrintPreviewCommand.Facing );
        }

        workspace.PrintPreview.Change( ( view, plan ) => plan.Go( view, 2 ) );
        var before = await host.Session.CaptureRevisionWithDraftsAsync( TestContext.Current.CancellationToken );

        host.Render = _ => PrintWithOpening( 5 );
        StateGutter( host, 13m );
        workspace.QueuePrintPreview();
        await workspace.PrintPreviewTask;

        Assert.Equal( 7, workspace.PrintPreview.Artifacts!.PageCount );
        Assert.Equal( 5, workspace.PrintPreview.View.Page );
        Assert.Equal( 5, workspace.PrintPreview.View.Side );
        var after = await host.Session.CaptureRevisionWithDraftsAsync( TestContext.Current.CancellationToken );
        Assert.Equal( before.Resources.Count, after.Resources.Count );
        Assert.All( before.Resources, item => Assert.Equal( item.Value.ToArray(), after.Resources[ item.Key ].ToArray() ) );
    }

    // The place of the editor replaced the one in the preview each time the workspace was opened. It does so only when it moved meanwhile.
    [ AvaloniaTheory ]
    [ InlineData( false, 3 ) ]
    [ InlineData( true, 0 ) ]
    public async Task ThePassageOutlivesAnotherWorkspace( bool editorMoves, int page )
    {
        var host = await LongBookHostAsync();
        host.Session.Workspace.ActivePath = Passage.Path;
        using var workspace = new PrintWorkspace( host );
        host.Render = _ => PrintWithOpening( 1 );
        workspace.QueuePrintPreview();
        await workspace.PrintPreviewTask;
        Assert.Equal( 1, workspace.PrintPreview.View.Page );
        workspace.PrintPreview.Change( ( view, plan ) => plan.Go( view, 2 ) );

        host.PreviewOffered = false;
        workspace.QueuePrintPreview();
        if ( editorMoves )
        {
            host.Session.Workspace.ActivePath = Opening.Path;
        }

        host.PreviewOffered = true;
        host.Render = _ => PrintWithOpening( 2 );
        StateGutter( host, 13m );
        workspace.QueuePrintPreview();
        await workspace.PrintPreviewTask;
        Assert.Equal( page, workspace.PrintPreview.View.Page );
    }

    /// <summary>A print with the stated count of pages before a passage of two, each of which begins with a paragraph of its own.</summary>
    private static PrintArtifacts PrintWithOpening( int pages )
    {
        var sources = Enumerable.Repeat( ImmutableArray.Create( Opening ), pages );
        return new( [ ( byte ) pages ], [ ( byte ) pages ], pages + 2, 100, 100, PreviewSheets( pages + 2 ), [], [] )
        {
            PageSources = [ .. sources, [ Passage ], [ Passage with
            {
                Fragment = "c"
            } ] ]
        };
    }
}
