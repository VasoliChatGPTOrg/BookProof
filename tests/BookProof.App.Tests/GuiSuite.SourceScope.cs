using BookProof.App.Dialogs.Source;

internal sealed partial class GuiSuite
{
    private void ScopeSourceChanges()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Sources</title></head><body>";
        const string tag = "<p id='first' class=''>";
        const string first = chapter + tag + "Alpha</p><p id='second' class=''>Beta</p></body></html>";
        const string second = chapter + "<p class=''>Other</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", tag, 0 );
        var start = editor.CaretOffset;
        new SourceSelection( start, start + tag.Length ).Restore( editor, true );
        Execute( studio, "scope-source-selection" );
        var ( selection, formatting ) = OpenTextDialog<ScopedSourcePreviewDialog>( studio, "format-source" );
        Check( selection.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 1 );
        InvokeTextDialogButton( selection, UiText.Apply, formatting );
        var formatted = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        Check( formatted != first && formatted.Contains( "<p id='second' class=''>Beta", StringComparison.Ordinal ) );
        Check( studio.Session.Project.After.GetDocumentSource( "second.xhtml" ) == second );
        Execute( studio, "undo" );

        Execute( studio, "scope-source-book" );
        foreach ( var action in new[] { UiText.Cancel, UiText.Apply } )
        {
            var ( options, cleaning ) = OpenTextDialog<ScopedSourceCleanupOptionsDialog>( studio, "clean-html" );
            options.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.Preview ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => studio.OwnedWindows.OfType<ScopedSourcePreviewDialog>().Any() || cleaning.IsCompleted );
            var preview = studio.OwnedWindows.OfType<ScopedSourcePreviewDialog>().Single();
            Check( preview.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 2 );
            InvokeTextDialogButton( preview, action, cleaning );
            var current = studio.Session.Project.After!;
            Check( current.GetDocumentSource( "book.xhtml" ) == Expected( first, action ) && current.GetDocumentSource( "second.xhtml" ) == Expected( second, action ) );
        }
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();

        static string Expected( string source, string action ) => action == UiText.Cancel ? source : source.Replace( "class=''", "", StringComparison.Ordinal );
    }
}
