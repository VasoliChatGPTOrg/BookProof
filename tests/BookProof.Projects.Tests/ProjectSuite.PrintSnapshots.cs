using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

// #667. These print scenarios exercise project snapshots and persistence without a print engine.
public sealed partial class ProjectSuite
{
    // Issue #591 ("Implement before/after print comparison" from "the same artifact as the PDF"; "Preserve original"): the
    // before print of the Original is made from an immutable snapshot of the Original as it is, which taking it never
    // changes, even while the Revision holds an invalid draft; without an Original there is none.
    [ Fact( DisplayName = "The Original snapshot for the before print reads the Original as it is and changes neither book, draft nor history" ) ]
    public async Task PreservesOriginalSnapshot()
    {
        var session = await CssSession();
        var invalid = session.Open( BookSide.Revision, "b.xhtml" );
        invalid.Update( "<html" );
        var ( books, history ) = ( BookSnapshots( session ), session.ChangeVersion );
        var original = session.CaptureOriginal( ct: TestContext.Current.CancellationToken ) ?? throw new InvalidOperationException( "No snapshot of the Original was taken" );
        Assert.True( original.TryGetResource( "a.xhtml", out var bytes )
            && Encoding.UTF8.GetString( bytes.AsSpan() ).Contains( "Alpha", StringComparison.Ordinal )
            && !original.TryGetResource( "b.xhtml", out _ ),
            "The snapshot is not the Original" );
        Assert.True( SameBooks( session, books.Original, books.Revision )
            && invalid is { Modified: true, Draft: "<html" }
            && session.ChangeVersion == history
            && !session.CanUndo, "Taking the snapshot changed a book, the invalid draft or the history" );
        Assert.True( new EditingSession( new ReviewProject() ).CaptureOriginal( ct: TestContext.Current.CancellationToken ) is null, "A snapshot was taken without an Original" );
        await Task.CompletedTask;
    }

    // Issue #591 ("independent pane weights"): the widths of the Revision and the print preview are kept apart from the
    // two book sides of Compare and survive the project file; invalid widths fall back to an even split.
    [ Fact( DisplayName = "The print preview pane keeps its own widths apart from the Compare panes and restores them from the project" ) ]
    public async Task RetainsPaneState()
    {
        var book = await Html( "<p>Pane widths do not change the book.</p>" );
        var saved = new WorkspaceState
        {
            TwoWayPaneWeights = [ 2, 3 ],
            PrintPreviewPaneWeights = [ 1, 3 ]
        };
        var clean = WorkspaceState.Restore( saved, null, book, false );
        Assert.True( clean.PrintPreviewWeights().SequenceEqual( [ .25, .75 ] )
            && Math.Abs( clean.SourcePaneWeights( 2 )[ 0 ] - .4 ) < 1e-9, "The print preview widths are not kept apart from the Compare widths" );
        var path = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await new ReviewProject
            {
                After = book,
                Workspace = clean
            }.SaveAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.Workspace.PrintPreviewWeights().SequenceEqual( [ .25, .75 ] )
                && loaded.Workspace.TwoWayPaneWeights.SequenceEqual( clean.TwoWayPaneWeights ), "The print preview widths did not survive the project file" );
        }
        finally
        {
            File.Delete( path );
        }

        saved.PrintPreviewPaneWeights = [ double.PositiveInfinity, 1 ];
        Assert.True( WorkspaceState.Restore( saved, null, book, false ).PrintPreviewWeights().SequenceEqual( [ .5, .5 ] )
            && new WorkspaceState().PrintPreviewWeights().SequenceEqual( [ .5, .5 ] ),
            "Invalid or missing print preview widths did not fall back to an even split" );
    }

    // Issue #688, from #591 ("The pane widths are not part of the layout presets"): an Edit layout keeps the widths of the Revision and the print
    // preview, invalid ones fall back to an even split, and a Compare layout or one saved before leaves the widths alone.
    [ Fact( DisplayName = "An Edit layout keeps the widths of the print preview while Compare and older layouts leave them alone" ) ]
    public void LayoutsKeepPrintPreviewWidths()
    {
        Assert.Equal( [ .25, .75 ], Kept( [ 1, 3 ], WorkspaceLayoutKind.Edit ) );
        Assert.Equal( [ .5, .5 ], Kept( [ double.NaN, 3 ], WorkspaceLayoutKind.Edit ) );
        Assert.Null( Kept( null, WorkspaceLayoutKind.Edit ) );
        Assert.Null( Kept( [ 1, 3 ], WorkspaceLayoutKind.Compare ) );
        Assert.Equal( [ .5, .5 ], WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit ).PrintPreviewWeights );
        Assert.Null( WorkspaceLayouts.Default( WorkspaceLayoutKind.PdfCompare ).PrintPreviewWeights );
        return;

        static List<double>? Kept( List<double>? widths, WorkspaceLayoutKind kind ) => WorkspaceLayouts.Normalize( new()
        {
            PrintPreviewWeights = widths
        }, kind ).PrintPreviewWeights;
    }

    // Issue #446 ("Use same immutable paginated and imposed artifacts for preview/output"; "Preserve ... canonical
    // EPUB"): the print is made from an immutable snapshot of the Revision as it reads with its valid drafts, and
    // taking it changes neither the book, its drafts nor the history; a draft that cannot be staged is refused.
    [ Fact( DisplayName = "The Revision snapshot for output reads valid drafts, leaves the book, drafts and history untouched, and refuses an invalid draft" ) ]
    public async Task CapturesValidDrafts()
    {
        var session = await CssSession();
        var before = BookSnapshots( session );
        Assert.True( Source( await session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ), "a.xhtml" ).Contains( "Alpha", StringComparison.Ordinal ), "The snapshot of a Revision without drafts is not the Revision" );
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        buffer.Update( buffer.Draft.Replace( "Alpha", "Omega", StringComparison.Ordinal ) );
        var version = session.ChangeVersion;
        var drafted = Source( await session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ), "a.xhtml" );
        Assert.True( drafted.Contains( "Omega", StringComparison.Ordinal )
            && !drafted.Contains( "Alpha", StringComparison.Ordinal ), "The snapshot does not read the draft: " + drafted );
        Assert.True( SameBooks( session, before.Original, before.Revision )
            && buffer.Modified
            && session.ChangeVersion == version
            && !session.CanUndo, "Taking the snapshot changed the book, the draft or the history" );
        buffer.Update( "<html" );
        Assert.True( ( await TransformRefusal( () => session.CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ) ) ).Length > 0
            && SameBooks( session, before.Original, before.Revision ), "An invalid draft was staged into the snapshot" );
        Assert.True( await TransformRefusal( () => new EditingSession( new ReviewProject() ).CaptureRevisionWithDraftsAsync( ct: TestContext.Current.CancellationToken ) ) == ProjectsErrors.OpenARevisionEPUBFirst, "A snapshot was taken without a Revision" );
        return;
        static string Source( BookSnapshot snapshot, string path ) => snapshot.TryGetResource( path, out var bytes ) ? Encoding.UTF8.GetString( bytes.AsSpan() ) : "";
    }
}
