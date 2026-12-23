using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Issues #578 (split a document right or down: both orientations, closing either view, a draft edited in one view appearing in
    // the other, saved with the workspace and restored on reopen, an invalid draft intact in both views) and #583 (more than one
    // view per document: one canonical draft and history, independent carets, safe disposal, compare and read-only boundaries).
    [ AvaloniaFact( DisplayName = "A document splits right or down into two views of one draft and history with their own carets, closes either view, survives reopening and keeps an invalid draft in both" ) ]
    public void DocumentSplitViews()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-code", "split-document-right" );
        var first = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( studio.SecondDocumentView is not null, "Split right did not open a second view" );
        var second = studio.SecondDocumentView!;
        // #654: primary and secondary editors share the same source defaults, with a separate caret per view.
        Assert.True( first.ShowLineNumbers && second.ShowLineNumbers && !first.WordWrap && !second.WordWrap );
        Assert.True( first.IsReadOnly == buffer.ReadOnly && second.IsReadOnly == buffer.ReadOnly );
        Assert.True( !ReferenceEquals( first, second ) && Split() is { ColumnDefinitions.Count: 3 } && first.Text == buffer.Draft && second.Text == buffer.Draft,
            "Split right did not show a second view of the draft beside the first" );

        // An edit in either view is the one draft and one history step; each view keeps its own caret.
        first.CaretOffset = 3;
        var at = second.Text.IndexOf( "beautiful", StringComparison.Ordinal );
        second.Document.Insert( at, "very " );
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer.Draft == second.Text && first.Text == second.Text && first.Text.Contains( "very beautiful", StringComparison.Ordinal ) && first.CaretOffset == 3,
            "An edit in the second view did not reach the draft and the first view, or moved the first caret" );
        second.CaretOffset = 10;
        first.Document.Insert( first.Text.IndexOf( "sublime", StringComparison.Ordinal ), "true " );
        Dispatcher.UIThread.RunJobs();
        Assert.True( second.Text == buffer.Draft && second.Text.Contains( "true sublime", StringComparison.Ordinal ) && second.CaretOffset == 10,
            "An edit in the first view did not reach the second, or moved its caret" );
        Execute( studio, "undo", "undo" );
        Assert.True( first.Text == buffer.Draft && second.Text == buffer.Draft && !buffer.Draft.Contains( "very ", StringComparison.Ordinal ), "Undo did not restore both views" );

        // An invalid draft stays in both views exactly as typed.
        second.Document.Insert( second.Text.IndexOf( "<p>", StringComparison.Ordinal ), "<broken" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer.Draft.Contains( "<broken<p>", StringComparison.Ordinal ) && first.Text == buffer.Draft && second.Text == buffer.Draft, "The invalid draft did not stay in both views" );
        Execute( studio, "undo" );

        // Down stacks the views; the split is saved with the workspace and restored with the project.
        Execute( studio, "split-document-down" );
        Assert.True( Split() is { RowDefinitions.Count: 3 } && studio.State.DocumentSplits is [ { Orientation: DocumentSplitOrientation.Down } ], "Split down did not stack the views" );
        ReopenProject( studio, "split-document.bookproof" );
        Assert.True( studio.State.DocumentSplits is [ { Path: "book.xhtml", Orientation: DocumentSplitOrientation.Down } ] && studio.SecondDocumentView is not null,
            "The split did not survive reopening the project" );

        // The second view closes by its command; comparison shows the books, not the split; closing the document ends the split.
        Execute( studio, "close-document-split" );
        Assert.True( studio.State.DocumentSplits.Count == 0 && studio.SecondDocumentView is null && Split() is null, "Closing the second view left it" );
        Execute( studio, "split-document-right" );
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Discard );
        Execute( studio, "close-document" );
        Assert.True( studio.State.DocumentSplits.Count == 0 && studio.SecondDocumentView is null, "Closing the document kept its split" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "A view change altered the book" );
        studio.CloseTestSession();
        return;

        Grid? Split() => studio.EditorHost.GetVisualDescendants().OfType<Grid>().FirstOrDefault( grid => grid.Classes.Contains( "studio-document-split" ) );
    }

    // Issue #623 (more than one document can be split at once, in scopes beyond the current HTML; preserve split persistence and
    // close behaviour of #578): two open documents keep their own splits, the pane shows the second view of whichever is shown,
    // Close second view ends only the shown document's split, both splits come back with the project, and the entire-EPUB
    // scope shows the active document's second view beside the whole book.
    [ AvaloniaFact( DisplayName = "Two open documents keep their own splits, the pane shows the shown document's split, close ends only its split and both survive reopening" ) ]
    public void SeveralDocumentSplits()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        Show( "book.xhtml" );
        Execute( studio, "split-document-right" );
        Show( "second.xhtml" );
        Execute( studio, "split-document-down" );
        Assert.True( studio.State.SplitOf( BookSide.Revision, "book.xhtml" )?.Orientation == DocumentSplitOrientation.Right
               && studio.State.SplitOf( BookSide.Revision, "second.xhtml" )?.Orientation == DocumentSplitOrientation.Down
               && studio.SecondDocumentView?.Text == studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft,
            "Splitting a second document ended the first document's split or did not show its own: "
            + string.Join( ", ", studio.State.DocumentSplits.Select( split => split.Path + " " + split.Orientation ) ) + "; active " + studio.State.ActivePath );

        Show( "book.xhtml" );
        Assert.True( studio.SecondDocumentView?.Text == studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft, "The pane did not show the shown document's split" );
        ReopenProject( studio, "several-splits.bookproof" );
        Assert.True( studio.State.DocumentSplits.Count == 2, "The splits did not survive reopening the project" );
        Show( "book.xhtml" );
        Execute( studio, "close-document-split" );
        Assert.True( studio.State.SplitOf( BookSide.Revision, "book.xhtml" ) is null && studio.State.SplitOf( BookSide.Revision, "second.xhtml" ) is not null
               && studio.SecondDocumentView is null,
            "Closing the second view did not end only the shown document's split" );

        // In the entire-EPUB scope the pane shows every document beside the active document's second view.
        Execute( studio, "entire-epub" );
        Show( "second.xhtml" );
        Assert.True( studio.State.ScopeFor( BookSide.Revision, studio.Session.Project.After! ) == BookViewScope.EntireEpub
               && studio.SecondDocumentView?.Text == studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft,
            "The entire-EPUB scope did not show the active document's second view" );
        SaveCapture( studio, "document-split-entire-epub.png" );
        studio.CloseTestSession();
        return;

        // Shows a document in the pane as the tab strip does: the active source changes and the pane is built again.
        void Show( string path )
        {
            studio.ActivateBookSource( BookSide.Revision, path );
            Pump( studio.RefreshLiveAsync() );
            Settle( studio );
        }
    }

    // Issue #623 (the secondary view can choose Code or Design independently; independent scroll; persistence; no cloned
    // editing engine or buffer): the second view's Design choice shows the draft's blocks with the first view's renderer, follows
    // an edit made in the first view, is kept when the project reopens, and Code brings the editable second view back.
    [ AvaloniaFact( DisplayName = "The second view shows the draft in Design, follows edits in the first view, survives reopening and returns to Code" ) ]
    public void SecondDesignView()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-code", "split-document-right" );
        ClickToggle( "StudioSecondViewDesign" );
        Assert.True( studio.State.SplitOf( BookSide.Revision, "book.xhtml" )?.View == EditorView.Design && studio.SecondDocumentView is null
               && DesignText().Contains( "beautiful and the sublime", StringComparison.Ordinal ),
            "The second view did not show the draft in Design: " + DesignText() );

        SaveCapture( studio, "second-design-view.png" );
        var first = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        first.Document.Insert( first.Text.IndexOf( "sublime", StringComparison.Ordinal ), "true " );
        Dispatcher.UIThread.RunJobs();
        Settle( studio );
        Assert.True( buffer.Draft.Contains( "true sublime", StringComparison.Ordinal ) && DesignText().Contains( "true sublime", StringComparison.Ordinal ),
            "The Design second view did not follow the first view's edit" );
        Execute( studio, "undo" );

        ReopenProject( studio, "second-design-view.bookproof" );
        Assert.True( studio.State.SplitOf( BookSide.Revision, "book.xhtml" )?.View == EditorView.Design && DesignText().Length > 0, "The Design second view did not survive reopening" );
        ClickToggle( "StudioSecondViewCode" );
        Assert.True( studio.State.SplitOf( BookSide.Revision, "book.xhtml" )?.View == EditorView.Code && studio.SecondDocumentView?.Text == studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft,
            "Code did not bring the editable second view back" );
        studio.CloseTestSession();
        return;

        void ClickToggle( string name )
        {
            InEditors<ToggleButton>( name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.RefreshLiveAsync() );
            Settle( studio );
            studio.UpdateLayout();
        }

        T InEditors<T>( string name ) where T : Control => studio.EditorHost.GetVisualDescendants().OfType<T>().First( control => control.Name == name );

        string DesignText() => studio.State.SplitOf( BookSide.Revision, "book.xhtml" )?.View != EditorView.Design
            ? ""
            : string.Join( "\n", InEditors<ScrollViewer>( "StudioSecondDesignView" ).GetVisualDescendants().OfType<TextBlock>().Select( block => block.Inlines?.Text ?? block.Text ) );
    }

    // Issue #579 (float a document in its own window: float and redock, closing the window redocks instead of closing the
    // document, position and size saved and restored within the monitors' work areas) on the view ownership of #583: the window
    // edits the document's one draft, the pane says where the document is, and the book never changes.
    [ AvaloniaFact( DisplayName = "A document floats into its own window that edits the same draft, keeps its bounds across reopening and redocks when the window closes" ) ]
    public void FloatingDocumentWindow()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var revision = Snapshot( studio.Session.Project.After! );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-code", "float-document" );
        Assert.True( studio is { FloatingDocumentWindow.IsVisible: true, FloatingDocumentView: not null, State.FloatingDocument.Path: "book.xhtml" }
            && !studio.Views[ BookSide.Revision ].Editors.ContainsKey( "book.xhtml" ),
            "Float did not move the document into its own window" );

        // The window's view is the document's draft.
        var view = studio.FloatingDocumentView!;
        view.Document.Insert( view.Text.IndexOf( "sublime", StringComparison.Ordinal ), "true " );
        Dispatcher.UIThread.RunJobs();
        Assert.True( buffer.Draft == view.Text && buffer.Draft.Contains( "true sublime", StringComparison.Ordinal ), "An edit in the floating window did not reach the draft" );
        Execute( studio, "undo" );
        Assert.True( view.Text == buffer.Draft && !buffer.Draft.Contains( "true ", StringComparison.Ordinal ), "Undo did not restore the floating view" );

        // The window's bounds are saved with the workspace and the window opens there again.
        var window = studio.FloatingDocumentWindow!;
        window.Width = 520;
        window.Height = 360;
        window.Position = new( 40, 60 );
        Dispatcher.UIThread.RunJobs();
        ReopenProject( studio, "floating-document.bookproof" );
        Assert.True( studio is { FloatingDocumentWindow: { IsVisible: true } floating, State.FloatingDocument: { Path: "book.xhtml", Bounds.HasPosition: true } }
            && Math.Abs( floating.Width - studio.State.FloatingDocument.Bounds.Width ) < 1,
            "The floating document did not reopen in its window with its bounds" );

        // Closing the window redocks the document instead of closing it.
        studio.FloatingDocumentWindow!.Close();
        Settle( studio );
        Assert.True( studio.FloatingDocumentWindow is null && studio.State.FloatingDocument is null && studio.State.ActivePath == "book.xhtml"
            && studio.Views[ BookSide.Revision ].Editors.ContainsKey( "book.xhtml" ),
            "Closing the floating window did not redock the document" );

        // Float and Redock by command; the book bytes stay unchanged.
        Execute( studio, "float-document", "redock-document" );
        Assert.True( studio.FloatingDocumentWindow is null && studio.State.FloatingDocument is null && Preserved( studio.Session.Project.After!, revision ),
            "Redock did not return the document, or the book changed" );
    }
}
