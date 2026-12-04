using Vipl.BookProof.App.Documents.Guides;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string AnnotatedSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Notes</title></head><body><p>Kant writes about the beautiful and the sublime.</p></body></html>";

    /// <summary>Selects a word of the annotated source in Code and runs an annotation command on it.</summary>
    private static AvaloniaEdit.TextEditor AnnotateWord( StudioWindow studio, string word, string command )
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

    private void ReadingAnnotationChecks()
    {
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
                ( AnnotationKind.Highlight, "beautiful", ( string? ) null, "yellow" ), ( AnnotationKind.Note, "sublime", "Compare §23", "green" ) ] )
                && studio.Session.HistoryCount == history + 2 && Preserved( book, bytes ),
                "The annotations were not recorded as two Undo steps without changing the book" );
            RenderFrame( studio );
            Check( studio.SourceAnnotations[ code ].Drawn >= 2, "Code did not draw both annotations" );

            Execute( studio, "view-design", "annotation-margin-left" );
            RenderFrame( studio );
            var flow = studio.EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>().Single( panel => panel.Children.Any( child => child.Tag is DocumentLocation { Side: BookSide.Revision } ) );
            var block = studio.Views[ BookSide.Revision ].DesignBlocks.Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) ).OfType<DesignTextBlock>().First();
            Check( block.Annotations.Count == 2 && block.AnnotationsDrawn >= 2 && flow.NotesDrawn == 1 && flow.NoteMargin.Side == AnnotationMargin.Left,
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
            Execute( studio, "redo" );
            Check( studio.State.Annotations.Length == 2, "Redo did not restore the note" );
            ReopenProject( studio, "annotations.bookproof" );
            Check( studio.State.Annotations.Length == 2 && studio.State.AnnotationDisplay.Margin == AnnotationMargin.Left && Preserved( studio.Session.Project.After!, bytes ),
                "The annotations or their margin did not survive reopening, or the book changed" );
            studio.CloseTestSession();
        } );
    }
}
