using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string AnnotatedSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Notes</title></head><body><p>Kant writes about the beautiful and the sublime.</p></body></html>";

    /// <summary>Selects a word of the annotated source in Code and runs an annotation command on it.</summary>
    private static TextEditor AnnotateWord( StudioWindow studio, string word, string command )
    {
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", word, 0 );
        code.Select( code.Text.IndexOf( word, StringComparison.Ordinal ), word.Length );
        Dispatcher.UIThread.RunJobs();
        Execute( studio, command );
        Dispatcher.UIThread.RunJobs();
        return studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
    }

    private static void RenderFrame( StudioWindow studio )
    {
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        using ( studio.CaptureRenderedFrame() )
        {
        }
    }

    private static ( TaskCompletionSource<AnnotationNoteChoice?> Answer, Task Pending ) BeginNote( StudioWindow studio )
    {
        var answer = new TaskCompletionSource<AnnotationNoteChoice?>( TaskCreationOptions.RunContinuationsAsynchronously );
        studio.DialogAnswers.AnnotationNote = ( _, _, _ ) => answer.Task;
        var pending = studio.ExecuteAsync( "annotate-note" );
        Check( !pending.IsCompleted );
        return ( answer, pending );
    }

    private void ReadingAnnotationChecks()
    {
        // #648 and #438 (bff53c85). The list of notes stays empty when the source changes.
        // Its identity alone cannot authorize a mark against the old offsets.
        Test( "An annotation note cannot commit after its selected source changes",
            () =>
        {
            const string word = "beautiful";
            var ( studio, code, original ) = OpenSourceSelection( AnnotatedSource, word, word.Length );
            var source = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var ( answer, pending ) = BeginNote( studio );
            code.Document.Text = original.Replace( word, "revised", StringComparison.Ordinal );
            Dispatcher.UIThread.RunJobs();
            var draft = source.Draft;
            Check( draft != original && draft == code.Text && studio.State.Annotations.IsEmpty );
            var history = studio.Session.HistoryCount;
            answer.SetResult( new( "Old excerpt", "blue" ) );
            Pump( pending );
            Check( studio.State.Annotations.IsEmpty && studio.Session.HistoryCount == history );
            Check( source.Draft == draft && code.Text == draft );
            studio.CloseTestSession();
        } );

        // #648 and #438. Reloading a project can recreate its empty annotation list in a different session.
        Test( "A pending annotation note cannot cross a project reload or edit the new history",
            () =>
        {
            var ( studio, _, _ ) = OpenSourceSelection( AnnotatedSource, "sublime", "sublime".Length );
            var path = Path.Combine( TempDirectory, "reload-note.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var original = studio.Session;
            Check( studio.State.Annotations.IsEmpty );
            var ( answer, pending ) = BeginNote( studio );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( !ReferenceEquals( original, studio.Session ) && studio.State.Annotations.IsEmpty );
            var version = studio.Session.ChangeVersion;
            var history = studio.Session.HistoryCount;
            answer.SetResult( new( "Obsolete note", "green" ) );
            Pump( pending );
            Check( studio.State.Annotations.IsEmpty );
            Check( studio.Session.HistoryCount == history && studio.Session.ChangeVersion == version );
            studio.CloseTestSession();
        } );

        // Issues #438 and #464: the shared range navigator cannot select or announce an obsolete annotation range.
        Test( "Opening an annotation does not report success after its draft changes during refresh",
            () =>
            {
                using var gate = new ValidationGate();
                var studio = OpenFindingsNavigationStudio( gate.Analysis, AnnotatedSource );
                Execute( studio, "mode-edit" );
                const string word = "sublime";
                AnnotateWord( studio, word, "annotate-highlight" );
                Execute( studio, "panel-annotations" );
                Find<ListBox>( studio, "StudioAnnotations" ).SelectedIndex = 0;
                var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
                var draft = buffer.Draft.Replace( "Kant writes", "A new passage precedes the annotation. Kant writes", StringComparison.Ordinal );

                studio.Session.Project.Before!.Resources[ "navigation-refresh.txt" ] = [ .. "changed"u8 ];
                gate.Blocked = true;
                var opening = studio.ExecuteAsync( "annotation-go" );
                gate.WhilePaused( opening, () => studio.Session.UpdateDraft( buffer, draft ) );
                Check( buffer.Draft == draft && buffer.Modified && studio.GlobalStatus.Text != UiText.Format( ReadingText.AnnotationOpened, word ),
                    "An outdated annotation reported that it opened or changed the draft" );
                studio.CloseTestSession();
            } );

        // Issue #438: highlights, underlines and notes are drawn in Code and Design, notes appear in the chosen margin, and the
        // annotations are listed, opened, undone and persisted without changing the book. Issue #501 (TD-54): only the note's Code
        // editor is read, so the highlight's is not kept.
        Test( "Annotations highlight, underline and note text in Code and Design, show notes in the chosen margin, list and open from their tool, undo and persist without changing the book",
            () =>
        {
            var studio = OpenRevisionSource( AnnotatedSource );
            var book = studio.Session.Project.After!;
            var bytes = Snapshot( book );
            var history = studio.Session.HistoryCount;
            AnnotateWord( studio, "beautiful", "annotate-highlight" );
            studio.DialogAnswers.AnnotationNote = ( excerpt, _, _ ) => Task.FromResult<AnnotationNoteChoice?>( excerpt == "sublime" ? new( "Compare §23", "green" ) : null );
            var code = AnnotateWord( studio, "sublime", "annotate-note" );
            Check( studio.State.Annotations.Select( annotation => ( annotation.Kind, annotation.Excerpt, annotation.Note, annotation.Color ) ).SequenceEqual( [
                ( AnnotationKind.Highlight, "beautiful", null, "yellow" ), ( AnnotationKind.Note, "sublime", "Compare §23", "green" ) ] )
                && studio.Session.HistoryCount == history + 2 && Preserved( book, bytes ),
                "The annotations were not recorded as two Undo steps without changing the book" );
            RenderFrame( studio );
            Check( studio.CodeView.Tools[ code ].Annotations.Drawn >= 2, "Code did not draw both annotations" );

            Execute( studio, "view-design", "annotation-margin-left" );
            RenderFrame( studio );
            var flow = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single( panel => panel.Children.Any( child => child.Tag is DocumentLocation { Side: BookSide.Revision } ) );
            var block = studio.Views[ BookSide.Revision ].DesignBlocks.Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) ).OfType<DesignTextBlock>().First();
            Check( block.Annotations.Count == 2 && block.AnnotationsDrawn >= 2 && flow is { NotesDrawn: 1, NoteMargin.Side: AnnotationMargin.Left },
                $"Design did not draw the marks or the margin note: {block.Annotations.Count} marks, {block.AnnotationsDrawn} drawn, {flow.NotesDrawn} notes" );
            SaveCapture( studio, "reading-annotations.png" );

            Execute( studio, "panel-annotations" );
            var list = Find<ListBox>( studio, "StudioAnnotations" );
            Find<TextBox>( studio, "StudioAnnotationFilter" ).Text = "§23";
            Dispatcher.UIThread.RunJobs();
            Check( list.Items.Count == 1, "The annotation search did not find the note" );
            list.SelectedIndex = 0;
            Execute( studio, "view-code", "annotation-go" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "sublime", "Go to did not select the annotated text" );

            Execute( studio, "undo" );
            Check( studio.State.Annotations.Single().Excerpt == "beautiful", "Undo did not remove the note" );
            // #438 and #655. A filtered panel follows undo and redo without reopening or losing its query.
            Check( list.Items.Count == 0 );
            Execute( studio, "redo" );
            Check( studio.State.Annotations.Length == 2, "Redo did not restore the note" );
            Check( list.Items.Cast<ViewChoice<ReadingAnnotation>>().Single().Value.Excerpt == "sublime" );
            ReopenProject( studio, "annotations.bookproof" );
            Check( studio.State.Annotations.Length == 2 && studio.State.AnnotationDisplay.Margin == AnnotationMargin.Left && Preserved( studio.Session.Project.After!, bytes ),
                "The annotations or their margin did not survive reopening, or the book changed" );
        } );
    }

    // Issue #604 (behavioral coverage for commands that no test named) of the #438 annotation requirements: an underline keeps
    // its own default color, Edit turns a highlight with a note into a note and changes its color, the margin commands set and
    // bound the note margins, Show hides and shows the marks, and Remove deletes one annotation as an Undo step; the book's
    // bytes never change.
    private void AnnotationCommandChecks() => Test( "Annotation underline, edit, remove, show and margin commands change only the project's annotations and their display, each as its own step",
        () =>
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var bytes = Snapshot( studio.Session.Project.After! );
        AnnotateWord( studio, "beautiful", "annotate-underline" );
        AnnotateWord( studio, "sublime", "annotate-highlight" );
        Check( studio.State.Annotations.Select( annotation => ( annotation.Kind, annotation.Color ) ).SequenceEqual( [ ( AnnotationKind.Underline, "blue" ), ( AnnotationKind.Highlight, "yellow" ) ] ),
            "Underline and highlight did not keep their default colors" );

        // Edit asks for the note and color of the selected annotation; a highlight with a note becomes a note.
        Execute( studio, "panel-annotations" );
        var list = Find<ListBox>( studio, "StudioAnnotations" );
        list.SelectedIndex = list.Items.Cast<ViewChoice<ReadingAnnotation>>().ToList().FindIndex( item => item.Value.Excerpt == "sublime" );
        studio.DialogAnswers.AnnotationNote = ( excerpt, note, color ) =>
            Task.FromResult<AnnotationNoteChoice?>( excerpt == "sublime" && note is null && color == "yellow" ? new( "See §29", "pink" ) : null );
        Execute( studio, "annotation-edit" );
        Check( studio.State.Annotations.Single( annotation => annotation.Excerpt == "sublime" ) is { Kind: AnnotationKind.Note, Note: "See §29", Color: "pink" },
            "Edit did not turn the highlight into a pink note" );

        // The margin commands choose the side and step the width within its bounds.
        Execute( studio, "annotation-margin-both" );
        Check( studio.State.AnnotationDisplay.Margin == AnnotationMargin.Both, "Both margins were not chosen" );
        Execute( studio, "annotation-margin-right" );
        var width = studio.State.AnnotationDisplay.MarginWidth;
        Execute( studio, "annotation-margin-wider" );
        Check( studio.State.AnnotationDisplay is { Margin: AnnotationMargin.Right } && studio.State.AnnotationDisplay.MarginWidth > width, "Wider did not widen the right margin" );
        Execute( studio, "annotation-margin-narrower", "annotation-margin-narrower" );
        Check( studio.State.AnnotationDisplay.MarginWidth < width, "Narrower did not narrow the margin" );
        for ( var step = 0; step < 20; step ++ )
        {
            Execute( studio, "annotation-margin-narrower" );
        }

        Check( studio.State.AnnotationDisplay.MarginWidth == AnnotationDisplay.MinimumMarginWidth, "Narrower went past the minimum margin width" );
        // #646 extends #604 (a11c7cf3). Hitting the saved minimum again cannot create another project edit.
        var atMinimum = studio.Session.ChangeVersion;
        Execute( studio, "annotation-margin-narrower" );
        Check( studio.Session.ChangeVersion == atMinimum );
        Execute( studio, "annotation-margin-none" );
        Check( studio.State.AnnotationDisplay.Margin == AnnotationMargin.None, "No margin was not chosen" );

        // Show hides the marks and shows them again without touching the annotations.
        var kept = studio.State.Annotations;
        Execute( studio, "annotations-show" );
        Check( !studio.State.AnnotationDisplay.Shown && studio.State.Annotations == kept, "Show did not hide the marks, or it changed them" );
        Execute( studio, "annotations-show" );
        Check( studio.State.AnnotationDisplay.Shown, "Show did not show the marks again" );

        // Remove deletes the selected annotation as one Undo step.
        list.SelectedIndex = list.Items.Cast<ViewChoice<ReadingAnnotation>>().ToList().FindIndex( item => item.Value.Excerpt == "beautiful" );
        var history = studio.Session.HistoryCount;
        Execute( studio, "annotation-remove" );
        Check( studio.State.Annotations.Single().Excerpt == "sublime" && studio.Session.HistoryCount == history + 1, "Remove did not delete the underline as one step" );
        Execute( studio, "undo" );
        Check( studio.State.Annotations.Length == 2 && Preserved( studio.Session.Project.After!, bytes ), "Undo did not restore the underline, or the book changed" );
        studio.CloseTestSession();
    } );
}
