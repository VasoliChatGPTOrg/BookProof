namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    // Issue #623 (more than one document can be split at once; preserve the #578 persistence of a split): each open document
    // keeps its own split, splitting it again replaces only its own, a project saved with the one split of #578 reads it
    // into the list and does not write the old field again, a split of a document that is not open is dropped, and a
    // renamed or closed document keeps or ends only its own split.
    private async Task DocumentSplitChecks()
    {
        await Test( "Several open documents keep their own splits, a project's earlier single split is read into them, and rename or close changes only that document's split",
            async () =>
            {
                var book = await ChapterBook( ( "a.xhtml", "<p>A</p>" ), ( "b.xhtml", "<p>B</p>" ), ( "c.xhtml", "<p>C</p>" ) );
                var saved = new WorkspaceState
                {
                    DocumentSplit = new( BookSide.Revision, "c.xhtml", DocumentSplitOrientation.Right )
                };
                saved.Split( BookSide.Revision, "a.xhtml", DocumentSplitOrientation.Right );
                saved.Split( BookSide.Revision, "b.xhtml", DocumentSplitOrientation.Down );
                saved.Split( BookSide.Revision, "a.xhtml", DocumentSplitOrientation.Down );
                saved.Split( BookSide.Revision, "missing.xhtml", DocumentSplitOrientation.Down );
                Check( saved.DocumentSplits.Count( split => split.Path == "a.xhtml" ) == 1, "Splitting a document again kept its earlier split" );

                var restored = WorkspaceState.Restore( saved, null, book, false );
                Check( restored.SplitOf( BookSide.Revision, "a.xhtml" )?.Orientation == DocumentSplitOrientation.Down
                       && restored.SplitOf( BookSide.Revision, "b.xhtml" )?.Orientation == DocumentSplitOrientation.Down
                       && restored.SplitOf( BookSide.Revision, "c.xhtml" )?.Orientation == DocumentSplitOrientation.Right
                       && restored.SplitOf( BookSide.Revision, "missing.xhtml" ) is null && restored.DocumentSplits.Count == 3 && restored.DocumentSplit is null,
                    "The splits, or the earlier single split, did not come back for exactly the open documents" );

                restored.RenameResource( BookSide.Revision, "b.xhtml", "renamed.xhtml" );
                Check( restored.SplitOf( BookSide.Revision, "renamed.xhtml" )?.Orientation == DocumentSplitOrientation.Down && restored.SplitOf( BookSide.Revision, "b.xhtml" ) is null
                       && restored.DocumentSplits.Count == 3,
                    "Renaming a split document did not move only its split" );
                restored.CloseOpenDocument( book, new( BookSide.Revision, "a.xhtml" ) );
                Check( restored.SplitOf( BookSide.Revision, "a.xhtml" ) is null && restored.DocumentSplits.Count == 2, "Closing a split document did not end only its split" );
            } );
    }
}
