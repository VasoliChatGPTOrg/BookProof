namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string ProofingPanelSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Panel</title></head><body><p>Lead paragraph</p></body></html>";

    private void TypographyProofingChecks()
    {
        Test( "Typography proofing lists only language-aware typography findings without changing text and navigates to the exact range",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Proof</title></head><body><p>Rekao je \"zdravo\" , zar ne</p></body></html>";
            var studio = OpenRevisionSource( source );
            var candidates = ReadProofingCandidates( studio, "proof-typography" );
            Check( candidates.Select( candidate => candidate.Suggestion?.After ).SequenceEqual( [ "„", "“", "" ] ) && candidates.All( candidate => candidate.OcrArtifact is null )
                && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
                "The typography findings were wrong or the text changed" );
            Execute( studio, "proof-issue-next" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "\"", "The first finding's exact range was not selected" );
            studio.CloseTestSession();
        } );

        Test( "Source panel shares the active live buffer and caret, keeps an invalid draft and leaves the main view when hidden",
            () =>
        {
            var ( studio, code, original ) = OpenSourceAt( ProofingPanelSource, "Lead", 0 );
            Execute( studio, "panel-source" );
            var panel = studio.SourcePanelEditor;
            Dispatcher.UIThread.RunJobs();
            Check( panel.Text == original && studio.ToolDock is { } dock && !dock.IsHidden( "source" ), "The source panel did not show the active resource" );
            panel.CaretOffset = original.IndexOf( "paragraph", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            Check( code.CaretOffset == panel.CaretOffset, "The main code view did not follow the panel caret" );

            panel.Text = "<html";
            Dispatcher.UIThread.RunJobs();
            var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
            Check( buffer.Draft == "<html" && buffer.Error is not null, "The invalid draft did not reach the shared buffer" );
            Execute( studio, "panel-source" );
            Dispatcher.UIThread.RunJobs();
            Check( studio.ToolDock!.IsHidden( "source" ) && buffer.Draft == "<html" && studio.State.ActivePath == "book.xhtml", "Hiding the panel changed the draft or the main view" );
            studio.CloseTestSession();
        } );
    }

    private void BookmarkPanelChecks()
    {
        Test( "Bookmarks panel adds the selected range, keeps Contents independent, survives a project reload and returns to the range",
            () =>
        {
            var ( studio, code, original ) = OpenSourceSelection( ProofingPanelSource, "paragraph", "paragraph".Length );
            var dock = studio.ToolDock!;
            var contentsHidden = dock.IsHidden( WorkspaceDockingState.BookPane );
            Execute( studio, "panel-bookmarks" );
            Check( !dock.IsHidden( "bookmarks" ) && dock.IsHidden( WorkspaceDockingState.BookPane ) == contentsHidden, "The bookmarks panel was not shown on its own" );
            Execute( studio, "bookmark-add" );
            var bookmark = studio.State.Bookmarks.Single();
            Check( bookmark is { Path: "book.xhtml", Excerpt: "paragraph" } && studio.SelectedBookmark == bookmark && code.Text == original,
                "The bookmark was not added from the selection or the source changed" );

            ReopenProject( studio, "bookmarks.bookproof" );
            Check( studio.State.Bookmarks.Single() == bookmark, "The bookmark was not persisted with the project" );
            var list = Find<ListBox>( studio, "StudioBookmarks" );
            list.SelectedIndex = 0;
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Lead", 0 );
            Execute( studio, "bookmark-go" );
            Dispatcher.UIThread.RunJobs();
            var reopened = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( reopened.SelectedText == "paragraph", "Going to the bookmark did not select its range: " + reopened.SelectedText );

            Execute( studio, "bookmark-remove" );
            Check( studio.State.Bookmarks.Count == 0 && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original, "Removing the bookmark changed the book" );
            studio.CloseTestSession();
        } );
    }
}
