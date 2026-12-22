

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    private const string ProofingPanelSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Panel</title></head><body><p>Lead paragraph</p></body></html>";

    [ AvaloniaFact( DisplayName = "Typography proofing lists only language-aware typography findings without changing text and navigates to the exact range" ) ]
    public void TypographyProofingListsOnlyTypography()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Proof</title></head><body><p>Rekao je \"zdravo\" , zar ne</p></body></html>";
        var studio = OpenRevisionSource( source );
        var candidates = ReadProofingCandidates( studio, "proof-typography" );
        Assert.True( candidates.Select( candidate => candidate.Suggestion?.After ).SequenceEqual( [ "„", "“", "" ] ) && candidates.All( candidate => candidate.OcrArtifact is null )
            && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source,
            "The typography findings were wrong or the text changed" );
        Execute( studio, "proof-issue-next" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "\"", "The first finding's exact range was not selected" );
    }

    [ AvaloniaFact( DisplayName = "Source panel shares the active live buffer and caret, keeps an invalid draft and leaves the main view when hidden" ) ]
    public void SourcePanelSharesActiveLiveBuffer()
    {
        var ( studio, code, original ) = OpenSourceAt( ProofingPanelSource, "Lead", 0 );
        Execute( studio, "panel-source" );
        var panel = studio.SourcePanelEditor;
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.Text == original && studio.ToolDock is { } dock && !dock.IsHidden( "source" ), "The source panel did not show the active resource" );
        panel.CaretOffset = original.IndexOf( "paragraph", StringComparison.Ordinal );
        Dispatcher.UIThread.RunJobs();
        Assert.True( code.CaretOffset == panel.CaretOffset, "The main code view did not follow the panel caret" );

        panel.Text = "<html";
        Dispatcher.UIThread.RunJobs();
        var buffer = studio.Session.FindBuffer( BookSide.Revision, "book.xhtml" )!;
        Assert.True( buffer is { Draft: "<html", Error: not null }, "The invalid draft did not reach the shared buffer" );
        Execute( studio, "panel-source" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.ToolDock!.IsHidden( "source" ) && buffer.Draft == "<html" && studio.State.ActivePath == "book.xhtml", "Hiding the panel changed the draft or the main view" );
    }

    [ AvaloniaFact( DisplayName = "Bookmarks panel adds the selected range, keeps Contents independent, survives a project reload and returns to the range" ) ]
    public void BookmarksPanelAddsSelectedRange()
    {
        var ( studio, code, original ) = OpenSourceSelection( ProofingPanelSource, "paragraph", "paragraph".Length );
        var dock = studio.ToolDock!;
        var contentsHidden = dock.IsHidden( WorkspaceDockingState.BookPane );
        Execute( studio, "panel-bookmarks" );
        Assert.True( !dock.IsHidden( "bookmarks" ) && dock.IsHidden( WorkspaceDockingState.BookPane ) == contentsHidden, "The bookmarks panel was not shown on its own" );
        Execute( studio, "bookmark-add" );
        var bookmark = studio.State.Bookmarks.Single();
        Assert.True( bookmark is { Path: "book.xhtml", Excerpt: "paragraph" } && studio.SelectedBookmark == bookmark && code.Text == original,
            "The bookmark was not added from the selection or the source changed" );

        ReopenProject( studio, "bookmarks.bookproof" );
        Assert.True( studio.State.Bookmarks.Single() == bookmark, "The bookmark was not persisted with the project" );
        var list = Find<ListBox>( studio, "StudioBookmarks" );
        list.SelectedIndex = 0;
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Lead", 0 );
        Execute( studio, "bookmark-go" );
        Dispatcher.UIThread.RunJobs();
        var reopened = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( reopened.SelectedText == "paragraph", "Going to the bookmark did not select its range: " + reopened.SelectedText );

        Execute( studio, "bookmark-remove" );
        Assert.True( studio.State.Bookmarks.Count == 0 && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original, "Removing the bookmark changed the book" );
    }
}
