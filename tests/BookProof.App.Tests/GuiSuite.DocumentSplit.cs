namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issues #578 (split a document right or down: both orientations, closing either view, a draft edited in one view appearing in
    // the other, saved with the workspace and restored on reopen, an invalid draft intact in both views) and #583 (more than one
    // view per document: one canonical draft and history, independent carets, safe disposal, compare and read-only boundaries).
    private void DocumentSplitViews() => Test( "A document splits right or down into two views of one draft and history with their own carets, closes either view, survives reopening and keeps an invalid draft in both",
        () =>
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-code", "split-document-right" );
        var first = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( studio.SecondDocumentView is not null, "Split right did not open a second view" );
        var second = studio.SecondDocumentView!;
        Check( !ReferenceEquals( first, second ) && Split() is { ColumnDefinitions.Count: 3 } && first.Text == buffer.Draft && second.Text == buffer.Draft,
            "Split right did not show a second view of the draft beside the first" );

        // An edit in either view is the one draft and one history step; each view keeps its own caret.
        first.CaretOffset = 3;
        var at = second.Text.IndexOf( "beautiful", StringComparison.Ordinal );
        second.Document.Insert( at, "very " );
        Dispatcher.UIThread.RunJobs();
        Check( buffer.Draft == second.Text && first.Text == second.Text && first.Text.Contains( "very beautiful", StringComparison.Ordinal ) && first.CaretOffset == 3,
            "An edit in the second view did not reach the draft and the first view, or moved the first caret" );
        second.CaretOffset = 10;
        first.Document.Insert( first.Text.IndexOf( "sublime", StringComparison.Ordinal ), "true " );
        Dispatcher.UIThread.RunJobs();
        Check( second.Text == buffer.Draft && second.Text.Contains( "true sublime", StringComparison.Ordinal ) && second.CaretOffset == 10,
            "An edit in the first view did not reach the second, or moved its caret" );
        Execute( studio, "undo", "undo" );
        Check( first.Text == buffer.Draft && second.Text == buffer.Draft && !buffer.Draft.Contains( "very ", StringComparison.Ordinal ), "Undo did not restore both views" );

        // An invalid draft stays in both views exactly as typed.
        second.Document.Insert( second.Text.IndexOf( "<p>", StringComparison.Ordinal ), "<broken" );
        Dispatcher.UIThread.RunJobs();
        Check( buffer.Draft.Contains( "<broken<p>", StringComparison.Ordinal ) && first.Text == buffer.Draft && second.Text == buffer.Draft, "The invalid draft did not stay in both views" );
        Execute( studio, "undo" );

        // Down stacks the views; the split is saved with the workspace and restored with the project.
        Execute( studio, "split-document-down" );
        Check( Split() is { RowDefinitions.Count: 3 } && studio.State.DocumentSplit is { Orientation: DocumentSplitOrientation.Down }, "Split down did not stack the views" );
        ReopenProject( studio, "split-document.bookproof" );
        Check( studio.State.DocumentSplit is { Path: "book.xhtml", Orientation: DocumentSplitOrientation.Down } && studio.SecondDocumentView is not null,
            "The split did not survive reopening the project" );

        // The second view closes by its command; comparison shows the books, not the split; closing the document ends the split.
        Execute( studio, "close-document-split" );
        Check( studio.State.DocumentSplit is null && studio.SecondDocumentView is null && Split() is null, "Closing the second view left it" );
        Execute( studio, "split-document-right" );
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Discard );
        Execute( studio, "close-document" );
        Check( studio.State.DocumentSplit is null && studio.SecondDocumentView is null, "Closing the document kept its split" );
        Check( Preserved( studio.Session.Project.After!, revision ), "A view change altered the book" );
        studio.CloseTestSession();
        return;

        Grid? Split() => studio.EditorHost.GetVisualDescendants().OfType<Grid>().FirstOrDefault( grid => grid.Classes.Contains( "studio-document-split" ) );
    } );
}
