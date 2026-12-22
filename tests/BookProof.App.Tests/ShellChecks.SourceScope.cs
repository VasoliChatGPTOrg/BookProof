using System.Xml.Linq;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    [ AvaloniaFact( DisplayName = "Source scope limits formatting to selected tags and previews whole-book cleanup with Cancel and Undo" ) ]
    public void ScopeSourceChanges()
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
        var ( selection, formatting ) = OpenViewDialog<ScopedSourcePreviewDialog>( studio, "format-source" );
        Assert.Single( selection.GetVisualDescendants().OfType<ListBox>().Single().Items );
        InvokeTextDialogButton( selection, ControlsText.Apply, formatting );
        var formatted = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        Assert.True( formatted != first && formatted.Contains( "<p id='second' class=''>Beta", StringComparison.Ordinal ) );
        Assert.True( studio.Session.Project.After.GetDocumentSource( "second.xhtml" ) == second );
        Execute( studio, "undo" );

        Execute( studio, "scope-source-book" );
        foreach ( var action in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( options, cleaning ) = OpenViewDialog<ScopedSourceCleanupOptionsDialog>( studio, "clean-html" );
            var preview = OpenSourceTransformPreview( studio, options, cleaning );
            Assert.Equal( 2, preview.GetVisualDescendants().OfType<ListBox>().Single().Items.Count );
            InvokeTextDialogButton( preview, action, cleaning );
            var current = studio.Session.Project.After!;
            Assert.True( current.GetDocumentSource( "book.xhtml" ) == Expected( first, action ) && current.GetDocumentSource( "second.xhtml" ) == Expected( second, action ) );
        }
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );

        // Issue #604 (commands no test named): the scope chooser offers the scope in use first and applies the chosen one
        // without changing either chapter.
        var ( chooser, scopes, choosing ) = OpenTextChoices( studio, "source-scope" );
        Assert.True( scopes.ItemCount == 3 && scopes.SelectedItem is ViewChoice<string> { Caption: var shown } && shown == RibbonText.RibbonWholeBook,
            "The scope chooser does not start at the whole book in use" );
        scopes.SelectedItem = scopes.Items.OfType<ViewChoice<string>>().Single( choice => choice.Caption == ControlsText.OptimizationSelection );
        InvokeTextDialogButton( chooser, ControlsText.Apply, choosing );
        Assert.True( studio.GlobalStatus.Text == ControlsText.OptimizationSelection, "The chosen scope was not applied: " + studio.GlobalStatus.Text );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
        return;

        static string Expected( string source, string action ) => action == ControlsText.Cancel ? source : source.Replace( "class=''", "", StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Format Source options preview safe physical line breaks and preserve the draft on Cancel and Undo" ) ]
    public void CheckConfiguredSourceFormatting()
    {
        const string prose = "Words in this paragraph fit on shorter physical lines when ordinary whitespace is collapsed by the XHTML renderer.";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Format</title></head><body><section><p id='one' class='prose'>" + prose
            + "</p><pre> A   B </pre></section></body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "paragraph", 0 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var ( options, configuring ) = OpenViewDialog<SourceFormatOptionsDialog>( studio, "source-format-options" );
        Find<NumericUpDown>( options, "SourceFormatWidth" ).Value = 52;
        Find<NumericUpDown>( options, "SourceFormatIndentation" ).Value = 3;
        var firstPreview = OpenSourceTransformPreview( studio, options, configuring );
        InvokeTextDialogButton( firstPreview, ControlsText.Cancel, configuring );
        Assert.True( buffer is { Draft: source, CanUndo: false } );

        var ( preview, formatting ) = OpenViewDialog<ScopedSourcePreviewDialog>( studio, "format-source" );
        InvokeTextDialogButton( preview, ControlsText.Apply, formatting );
        var formatted = buffer.Draft;
        var paragraph = XDocument.Parse( formatted ).Descendants( XName.Get( HtmlTags.Paragraph, XmlNamespaces.Xhtml ) ).Single();
        Assert.True( paragraph.Attribute( "id" )?.Value == "one" && paragraph.Value.Contains( '\n' ) );
        Assert.True( string.Join( ' ', paragraph.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ) == prose );
        Assert.True( formatted.Contains( "<pre> A   B </pre>", StringComparison.Ordinal ) &&
            editor.Text.AsSpan( editor.CaretOffset ).StartsWith( "paragraph", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == source );
        Execute( studio, "redo" );
        Assert.True( buffer.Draft == formatted );
    }

    private static Window OpenSourceTransformPreview( StudioWindow studio, Window options, Task operation )
    {
        options.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Preview ) )
            .RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => ViewWindows<ScopedSourcePreviewDialog>( studio ).Any() || operation.IsCompleted );
        return ViewWindows<ScopedSourcePreviewDialog>( studio ).Single();
    }
}
