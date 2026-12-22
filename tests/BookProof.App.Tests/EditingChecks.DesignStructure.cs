using Avalonia.Automation;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // Shared by the Design structure checks: the navigation book with markup appended to one document, opened as the revision and
    // shown in Design; returns the window and the new source. One owner for the steps, required by the duplicate-code gate
    // (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private ( StudioWindow Studio, string Source ) OpenDesignWithBody( string path, string markup )
    {
        var revision = NavigationBook();
        var source = AppendToBody( revision, path, markup );
        var studio = OpenRevision( revision );
        Execute( studio, "current-html", "view-design" );
        return ( studio, source );
    }

    // Shared by the Design structure checks: markup placed at the end of a document's body before the book is opened; returns the
    // new source. One owner for the two steps, required by the duplicate-code gate (CodeMetrics clones); owner request
    // 2026-12-06 to refactor instead of extending the test clone list.
    private static string AppendToBody( Book book, string path, string markup )
    {
        var source = book.GetDocumentSource( path ).Replace( "</body>", markup + "</body>" );
        Pump( book.ReplaceDocumentSourceAsync( path, source ) );
        return source;
    }

    [ AvaloniaFact( DisplayName = "Unsupported Design content opens its current Code location after another paragraph changes" ) ]
    public void UnsupportedDesignContentOpensCurrentCodeLocation()
    {
        const string path = "book.xhtml";
        const string markup = """
            <p id="before-widget">Text before the widget.</p>
            <widget id="book-widget" data-proof="preserve">Unrendered widget content</widget>
            """;
        var ( studio, _ ) = OpenDesignWithBody( path, markup );
        var buffer = studio.Session.Open( BookSide.Revision, path );
        var other = WriteDraft( studio, "nav.xhtml", "<html" );
        var paragraph = DesignParagraphWithId( studio, "before-widget" );
        paragraph.OpenEditor( 0, 0 );
        paragraph.Editor.Text += " Extra text changes the following source offset.";
        var draft = buffer.Draft;
        var expected = draft.IndexOf( "<widget", StringComparison.Ordinal );
        var button = studio.EditorHost.GetVisualDescendants().OfType<Button>()
            .Single( item => item.Tag is DocumentLocation { ElementId: "book-widget" } );
        Assert.True( AutomationProperties.GetHelpText( button ) == UiText.Format( DocumentSurfacesText.DesignMediaOpenInCode, "widget" ) );
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.Views[ BookSide.Revision ].Editors.TryGetValue( path, out var code ) && code.CaretOffset == expected );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        Assert.True( studio.State.Editor == EditorView.Code && editor.TextArea.IsKeyboardFocusWithin );
        Assert.True( editor.Text == draft && other.Draft == "<html", "Code navigation changed a pending draft" );

        Execute( studio, "view-design" );
        Assert.Contains( studio.EditorHost.GetVisualDescendants().OfType<Button>(), item => item.Tag is DocumentLocation { ElementId: "book-widget" } );
        Assert.True( buffer.Draft == draft, "Returning to Design changed the unsupported source" );
    }

    // Issue #9 (DESIGN-06): neutral proofing typography and reading fonts are kept apart from the EPUB styles and change
    // neither the book nor its draft. Issue #501 (TD-54): the scripted answer ignores the zoom it is given, so it is a
    // discard.
    [ AvaloniaFact( DisplayName = "Neutral proofing and reading fonts preserve the book typography and draft" ) ]
    public void NeutralProofingAndReadingFontsPreserveBookTypography()
    {
        const string path = "book.xhtml";
        const string markup = """<p id="proofing-text" style="font-size: 30px; color: #345678; text-align: right">Proofing <em>emphasis</em></p>""";
        var book = NavigationBook();
        var source = AppendToBody( book, path, markup );
        var studio = OpenRevision( book );
        var buffer = studio.Session.Open( BookSide.Revision, path );

        Assert.True( Paragraph() is { FontSize: 30, TextAlignment: TextAlignment.Right }, "EPUB typography did not reach Design" );
        studio.DialogAnswers.Presentation = ( paper, _ ) =>
        {
            paper.Typography = DocumentTypography.Proofing;
            paper.Font = ReadingFont.Monospace;
            return Task.FromResult<PresentationChoice?>( new( paper, 1.25 ) );
        };
        Execute( studio, "document-view-preferences" );
        var proofing = Paragraph();
        Assert.True( proofing.FontSize == StylePresentation.DefaultFontSize * 1.25, "Neutral proofing used the book font size" );
        Assert.True( proofing.TextAlignment == TextAlignment.Left, "Neutral proofing retained book alignment" );
        Assert.True( proofing.FontFamily == StudioControls.Mono, "The reading font override was ignored" );
        Assert.Contains( proofing.Inlines!.OfType<Run>(), run => run is { Text: "emphasis", FontStyle: FontStyle.Italic } );
        Assert.True( buffer.Draft == source && !buffer.Modified, "Reading preferences changed the draft" );

        Execute( studio, "reset-document-view" );
        Assert.True( Paragraph() is { FontSize: 30, TextAlignment: TextAlignment.Right }, "Reset did not restore EPUB typography" );
        Assert.Equal( ReadingFont.Book, studio.State.PresentationFor( BookSide.Revision ).Font );
        return;

        SelectableTextBlock Paragraph() => studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>()
            .Single( paragraph => paragraph.Tag is DocumentLocation { ElementId: "proofing-text" } );
    }

    [ AvaloniaFact( DisplayName = "Design renders lists table spans quotations notes and local images while preserving media source" ) ]
    public void DesignRendersListsTableSpansQuotationsNotes()
    {
        const string path = "book.xhtml";
        const string imageName = "Proof diagram";
        const string missingImage = "Missing diagram";
        const string png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAEElEQVR4nGMwDi0HIgYUCgA9PgX7e7qCYAAAAABJRU5ErkJggg==";
        const string markup = """
            <ol start="3" reversed="reversed">
              <li>First <ul><li>Nested</li></ul></li>
              <li value="7">Second</li>
              <li>Third</li>
            </ol>
            <blockquote><p>A quotation</p></blockquote>
            <table>
              <caption>Proof ledger</caption>
              <thead><tr><th colspan="2">Agreement</th></tr></thead>
              <tbody>
                <tr><th rowspan="2">Subject</th><td><p id="table-text">A table cell</p></td></tr>
                <tr><td>More evidence</td></tr>
              </tbody>
            </table>
            <aside epub:type="footnote" id="layout-note"><a epub:type="backlink" href="#ref1">Return to note reference</a><p>Footnote text</p></aside>
            <figure><img src="pictures/diagram.png" alt="Proof diagram"/><figcaption>Caption</figcaption></figure>
            <img src="pictures/missing.png" alt="Missing diagram"/>
            <p id="mixed-media">Inline figure <svg xmlns="http://www.w3.org/2000/svg"><text>Kept vector content</text></svg></p>
            """;
        var revision = NavigationBook();
        revision.Resources[ "pictures/diagram.png" ] = [ .. Convert.FromBase64String( png ) ];
        var source = AppendToBody( revision, path, markup );
        var studio = OpenRevision( revision );
        Execute( studio, "current-html", "view-design", "continuous" );

        var flow = studio.Views[ BookSide.Revision ].DesignFlow!;
        var markers = flow.GetVisualDescendants().OfType<Grid>()
            .Where( row => row.Classes.Contains( "studio-design-list-item" ) )
            .Select( row => ( ( TextBlock ) row.Children[ 0 ] ).Text );
        Assert.True( markers.SequenceEqual( new[] { "3.", "•", "7.", "6." } ), "Design lost list numbering or nesting" );
        Assert.Contains( flow.GetVisualDescendants().OfType<Border>(), item => item.Classes.Contains( "studio-design-quote" ) );
        var notes = flow.GetVisualDescendants().OfType<Border>()
            .Where( item => item.Classes.Contains( "studio-design-note" ) );
        var backlinks = notes.SelectMany( item => item.GetVisualDescendants().OfType<TextBlock>() );
        Assert.True( backlinks.Any( text => text.Text == "Return to note reference" ), "Design lost the backlink" );

        var table = flow.GetVisualDescendants().OfType<Grid>().Single( item => item.Classes.Contains( "studio-design-table" ) );
        Assert.True( Grid.GetColumnSpan( table.Children[ 0 ] ) == 2, "Design lost the column span" );
        Assert.True( Grid.GetRowSpan( table.Children[ 1 ] ) == 2, "Design lost the row span" );
        Assert.True( Grid.GetColumn( table.Children[ 3 ] ) == 1, "The last cell overlaps the row span" );
        var cellEditors = table.GetVisualDescendants().OfType<EditableDesignParagraph>();
        Assert.True( cellEditors.Any( paragraph => paragraph.Tag is DocumentLocation { ElementId: "table-text" } ), "The table lost its editable paragraph" );

        WaitForUi( () => flow.GetVisualDescendants().OfType<Image>().Any( image => image.Source is not null ) );
        var diagram = flow.GetVisualDescendants().OfType<Image>().Single( image => image.Source is not null && AutomationProperties.GetName( image ) == imageName );
        Assert.True( AutomationProperties.GetName( diagram ) == imageName, "The picture lost its alternate text" );
        var fallbacks = flow.GetVisualDescendants().OfType<TextBlock>().Select( item => item.Text ).ToArray();
        Assert.True( fallbacks.Contains( UiText.Format( DocumentSurfacesText.DesignImageOpenInCode, missingImage ) ) );
        WaitForUi( () => flow.GetVisualDescendants().OfType<Image>().Any( image => image.Source is not null &&
            AutomationProperties.GetName( image ) == DocumentSurfacesText.DesignBookImage ) );
        var mixed = flow.GetVisualDescendants().OfType<SelectableTextBlock>()
            .Single( item => item.Tag is DocumentLocation { ElementId: "mixed-media" } );
        Assert.True( mixed.Parent is not EditableDesignParagraph, "An editor exposed text that Design could not display" );

        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ path ];
        Assert.True( editor.Text == source, "Rendering changed the XHTML source" );
    }

    [ AvaloniaFact( DisplayName = "Design applies its CSS subset and offers Code help for preserved source" ) ]
    public void DesignAppliesCssSubset()
    {
        const string path = "book.xhtml";
        const string markup = """
            <p id="css-subset" style="font-size: 24px; line-height: 1.5; text-align: right; font-weight: bold; font-style: italic; color: #345678; transform: rotate(12deg)">Preview keeps this text.</p>
            <p id="css-hidden" style="display: none">Hidden paragraph</p>
            <script>document.getElementById('css-subset').textContent = 'Altered text';</script>
            """;
        var ( studio, source ) = OpenDesignWithBody( path, markup );

        var paragraphs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ToArray();
        var shown = paragraphs.Single( paragraph => paragraph.Tag is DocumentLocation { ElementId: "css-subset" } );
        Assert.True( shown is { FontSize: 24, LineHeight: 36, TextAlignment: TextAlignment.Right }, "Design lost supported sizing or alignment" );
        Assert.True( shown is { FontStyle: FontStyle.Italic, FontWeight: FontWeight.Bold }, "Design lost the configured font emphasis" );
        Assert.True( shown.Foreground is ISolidColorBrush brush && brush.Color == Color.Parse( "#345678" ), "Design lost the book text color" );
        Assert.True( shown.Inlines!.OfType<Run>().Single().Text == "Preview keeps this text.", "Design changed the literal book content" );
        Assert.True( paragraphs.All( paragraph => paragraph.Tag is not DocumentLocation { ElementId: "css-hidden" } ), "Design showed a hidden paragraph" );

        var mode = StatusViewButton( studio, "view-design" );
        Assert.True( studio.Commands[ "view-design" ].All( command => command.Classes.Contains( "studio-editor-active" ) ) );
        Assert.True( ToolTip.GetTip( mode ) as string == DocumentSurfacesText.DesignViewHelp );
        Assert.Contains( DocumentSurfacesText.DesignViewHelp, AutomationProperties.GetHelpText( mode ), StringComparison.Ordinal );

        Execute( studio, "view-code" );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ path ].Text == source, "Code lost source outside the CSS subset" );
    }
}
