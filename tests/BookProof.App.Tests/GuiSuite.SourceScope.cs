using System.Xml.Linq;
using Vipl.BookProof.App.Dialogs.Source;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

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
        InvokeTextDialogButton( selection, ControlsText.Apply, formatting );
        var formatted = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        Check( formatted != first && formatted.Contains( "<p id='second' class=''>Beta", StringComparison.Ordinal ) );
        Check( studio.Session.Project.After.GetDocumentSource( "second.xhtml" ) == second );
        Execute( studio, "undo" );

        Execute( studio, "scope-source-book" );
        foreach ( var action in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( options, cleaning ) = OpenTextDialog<ScopedSourceCleanupOptionsDialog>( studio, "clean-html" );
            var preview = OpenSourceTransformPreview( studio, options, cleaning );
            Check( preview.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 2 );
            InvokeTextDialogButton( preview, action, cleaning );
            var current = studio.Session.Project.After!;
            Check( current.GetDocumentSource( "book.xhtml" ) == Expected( first, action ) && current.GetDocumentSource( "second.xhtml" ) == Expected( second, action ) );
        }
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );

        // Issue #604 (commands no test named): the scope chooser offers the scope in use first and applies the chosen one
        // without changing either chapter.
        var ( chooser, scopes, choosing ) = OpenTextChoices( studio, "source-scope" );
        Check( scopes.ItemCount == 3 && scopes.SelectedItem is ViewChoice<string> { Caption: var shown } && shown == UiText.RibbonWholeBook,
            "The scope chooser does not start at the whole book in use" );
        scopes.SelectedItem = scopes.Items.OfType<ViewChoice<string>>().Single( choice => choice.Caption == ControlsText.OptimizationSelection );
        InvokeTextDialogButton( chooser, ControlsText.Apply, choosing );
        Check( studio.GlobalStatus.Text == ControlsText.OptimizationSelection, "The chosen scope was not applied: " + studio.GlobalStatus.Text );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
        return;

        static string Expected( string source, string action ) => action == ControlsText.Cancel ? source : source.Replace( "class=''", "", StringComparison.Ordinal );
    }

    private void CheckConfiguredSourceFormatting()
    {
        const string prose = "Words in this paragraph fit on shorter physical lines when ordinary whitespace is collapsed by the XHTML renderer.";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Format</title></head><body><section><p id='one' class='prose'>" + prose
            + "</p><pre> A   B </pre></section></body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "paragraph", 0 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var ( options, configuring ) = OpenTextDialog<SourceFormatOptionsDialog>( studio, "source-format-options" );
        Find<NumericUpDown>( options, "SourceFormatWidth" ).Value = 52;
        Find<NumericUpDown>( options, "SourceFormatIndentation" ).Value = 3;
        var firstPreview = OpenSourceTransformPreview( studio, options, configuring );
        InvokeTextDialogButton( firstPreview, ControlsText.Cancel, configuring );
        Check( buffer is { Draft: source, CanUndo: false } );

        var ( preview, formatting ) = OpenTextDialog<ScopedSourcePreviewDialog>( studio, "format-source" );
        InvokeTextDialogButton( preview, ControlsText.Apply, formatting );
        var formatted = buffer.Draft;
        var paragraph = XDocument.Parse( formatted ).Descendants( XName.Get( HtmlTags.Paragraph, XmlNamespaces.Xhtml ) ).Single();
        Check( paragraph.Attribute( "id" )?.Value == "one" && paragraph.Value.Contains( '\n' ) );
        Check( string.Join( ' ', paragraph.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ) == prose );
        Check( formatted.Contains( "<pre> A   B </pre>", StringComparison.Ordinal ) &&
            editor.Text.AsSpan( editor.CaretOffset ).StartsWith( "paragraph", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        Check( buffer.Draft == source );
        Execute( studio, "redo" );
        Check( buffer.Draft == formatted );
        studio.CloseTestSession();
    }

    private static ScopedSourcePreviewDialog OpenSourceTransformPreview( StudioWindow studio, Window options, Task operation )
    {
        options.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Preview ) )
            .RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.OwnedWindows.OfType<ScopedSourcePreviewDialog>().Any() || operation.IsCompleted );
        return studio.OwnedWindows.OfType<ScopedSourcePreviewDialog>().Single();
    }
}
