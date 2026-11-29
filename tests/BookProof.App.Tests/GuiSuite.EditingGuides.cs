using Avalonia.Automation;
using Avalonia.Media.Imaging;
using Avalonia.Input.Platform;

internal sealed partial class GuiSuite
{
    /// <summary>Opens the source in Design after checking that Code refuses a Design-only guide with its reason.</summary>
    private StudioWindow OpenDesignOnlyGuide( string source, string command, string codeReason )
    {
        var studio = OpenRevisionSource( source );
        Execute( studio, "view-code" );
        Check( studio.SearchCommandsFor( command ).Single( match => match.Id == command ).DisabledReason == codeReason, $"Code offered {command}, which it cannot draw" );
        Execute( studio, "view-design" );
        return studio;
    }

    /// <summary>The Design text runs drawn with the dotted direct formatting underline, in reading order.</summary>
    private static string[] DirectFormattingRuns( StudioWindow studio ) => studio.Views[ BookSide.Revision ].DesignBlocks
        .OrderBy( entry => entry.Key.Index )
        .Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) )
        .OfType<SelectableTextBlock>()
        .SelectMany( display => display.Inlines!.OfType<Avalonia.Controls.Documents.Run>() )
        .Where( run => run.TextDecorations?.Any( decoration => decoration.StrokeDashArray is { Count: > 0 } ) == true )
        .Select( run => run.Text ?? "" )
        .ToArray();

    private void EditingGuides()
    {
        Test( "Code whitespace and formatting marks toggle independently without replacing the editor or changing invalid draft history and selection",
            () =>
        {
            var studio = OpenRevision( GuideBook() );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var valid = code.Text;
            code.Text = "<html>\n\tbroken source  ";
            new SourceSelection( 18, 10 ).Restore( code, true );
            var version = studio.Session.ChangeVersion;
            var draft = buffer.Draft;
            Check( !code.Options.ShowSpaces && !code.Options.ShowTabs && !code.Options.ShowEndOfLine && !studio.State.ShowRuler );
            Execute( studio, "whitespace" );
            Check( code.Options.ShowSpaces && code.Options.ShowTabs && !code.Options.ShowEndOfLine );
            Execute( studio, "formatting-marks" );
            Check( code.Options.ShowEndOfLine && code.Options.ShowBoxForControlCharacters );
            Check( ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && code.IsKeyboardFocusWithin );
            Check( code.SelectionLength == 8 && code.CaretOffset == 10 && buffer.Draft == draft && studio.Session.ChangeVersion == version );
            Check( MenuChecked( studio, "whitespace" ) && MenuChecked( studio, "formatting-marks" ) );
            Execute( studio, "whitespace" );
            Check( !code.Options.ShowSpaces && !code.Options.ShowTabs && code.Options.ShowEndOfLine );
            Execute( studio, "undo" );
            Check( buffer.Draft == valid, "View toggles added a draft history entry" );
            Execute( studio, "redo" );
            Check( buffer.Draft == draft );
            studio.CloseTestSession();
        } );

        Test( "Native Design guides paint over the presenter while retaining focus caret Unicode copy and IME composition",
            () =>
        {
            var studio = OpenRevision( GuideBook() );
            Execute( studio, "view-design" );
            var paragraph = GuideParagraph( studio );
            paragraph.OpenEditor( 3, 3 );
            var edit = ( DesignParagraphTextBox ) paragraph.Editor;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var text = edit.Text!;
            var source = buffer.Draft;
            var version = studio.Session.ChangeVersion;
            Execute( studio, "whitespace", "formatting-marks" );
            Check( ReferenceEquals( paragraph, GuideParagraph( studio ) ) && edit.IsKeyboardFocusWithin && edit.CaretIndex == 3 );
            Check( edit.Text == text && buffer.Draft == source && studio.Session.ChangeVersion == version && !buffer.CanUndo );
            studio.UpdateLayout();
            var overlay = edit.GetVisualDescendants().OfType<DesignEditorGuides>().Single();
            PaintGuideControl( edit );
            Check( overlay.Presenter is DesignParagraphPresenter && overlay.MarksDrawn >= 5 && !overlay.IsHitTestVisible,
                "The native editor did not draw its noninteractive guide overlay" );
            var presenter = overlay.Presenter!;
            presenter.PreeditText = "č ";
            PaintGuideControl( edit );
            Check( presenter.TextLayout.TextLines.Count > 0 && overlay.MarksDrawn >= 6 && edit.Text == text && buffer.Draft == source );
            presenter.PreeditText = null;
            edit.SelectAll();
            edit.Copy();
            var copied = studio.Clipboard!.TryGetTextAsync();
            Pump( copied );
            Check( copied.GetAwaiter().GetResult() == text, "Formatting marks entered the copied author text" );
            studio.CloseTestSession();
        } );

        Test( "Displayed guides preserve shaped text geometry inline selection and Original bytes and disappear independently",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = GuideBook();
            var original = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Original, book ) );
            Execute( studio, "view-design" );
            var display = ( DesignTextBlock ) EditableDesignParagraph.DisplayOf( studio.Views[ BookSide.Original ].DesignBlocks
                .Single( item => item.Value.Tag is DocumentLocation { ElementId: "guides" } ).Value )!;
            DesignTextSelection.Select( display, 1, 5 );
            studio.UpdateLayout();
            var layout = display.TextLayout;
            var height = layout.Height;
            var width = layout.WidthIncludingTrailingWhitespace;
            var selected = display.SelectedText;
            Execute( studio, "whitespace" );
            PaintGuideControl( display );
            var spaces = display.MarksDrawn;
            Check( spaces >= 3 && display.TextLayout.Height == height && display.TextLayout.WidthIncludingTrailingWhitespace == width );
            Execute( studio, "formatting-marks" );
            PaintGuideControl( display );
            Check( display.MarksDrawn > spaces && display.SelectedText == selected && !studio.Session.HasDrafts && Preserved( book, original ) );
            Execute( studio, "whitespace", "formatting-marks" );
            PaintGuideControl( display );
            Check( display.MarksDrawn == 0 && display.SelectedText == selected && Preserved( book, original ) );
            studio.CloseTestSession();
        } );

        Test( "Guide and ruler preferences survive project saving and EPUB export stays byte-identical",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = GuideBook();
            var original = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var dirty = studio.Session.Dirty;
            Execute( studio, "view-split", "whitespace", "formatting-marks", "ruler", "show-blocks" );
            Check( studio.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() );
            Check( !studio.Session.HasDrafts && studio.Session.Dirty == dirty );
            var archive = Completed( book.ExportBytesAsync() );
            var reloaded = Completed( Book.LoadBytesAsync( "guides.epub", archive ) );
            Check( Preserved( reloaded, original ), "View guides changed the exported EPUB resources" );
            var path = Path.Combine( temp, "editing-guides.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var restored = OpenStudio( "edit" );
            Pump( restored.LoadProjectLiveAsync( path ) );
            Check( restored.State.ShowWhitespace && restored.State.ShowFormattingMarks && restored.State.ShowRuler && restored.State.ShowBlockBoundaries );
            Check( restored.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Options.ShowSpaces
                && restored.EditorHost.GetVisualDescendants().OfType<DocumentRuler>().Any() );
            Check( Preserved( restored.Session.Project.After!, original ) );
            studio.CloseTestSession();
            restored.CloseTestSession();
        } );

        Test( "Block boundaries outline nested Design structures without changing zoom geometry or document bytes",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Blocks</title></head><body>"
                + "<ul><li><p>Outer</p><ul><li>Inner</li></ul></li></ul><table><tr><td><p>Cell</p></td></tr></table></body></html>";
            var studio = OpenDesignOnlyGuide( source, "show-blocks", UiText.BlockBoundariesRequireDesign );
            var pane = studio.Views[ BookSide.Revision ];
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            foreach ( var zoom in new[] { 100d, 150d } )
            {
                studio.ZoomSlider.Value = zoom;
                Execute( studio, "zoom-active" );
                var flow = pane.DesignFlow!;
                studio.UpdateLayout();
                var boundaries = flow.BlockBoundaries.ToArray();
                Check( boundaries.Length >= 4, "Expected nested list rows, a table and a cell" );
                Execute( studio, "show-blocks" );
                Check( flow.ShowBlockBoundaries && ReferenceEquals( flow, pane.DesignFlow ) );
                Check( flow.BlockBoundaries.SequenceEqual( boundaries ) );
                PaintGuideControl( flow );
                Execute( studio, "show-blocks" );
                Check( !flow.ShowBlockBoundaries && flow.BlockBoundaries.SequenceEqual( boundaries ) );
            }
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts );
            studio.CloseTestSession();
        } );

        Test( "Direct formatting marks underline only directly formatted text and leave the book and history unchanged",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Direct</title></head><body>"
                + "<p class='bp-body'>Named only.</p><p><span style='color:red'>local</span> inherited</p>"
                + "<p><span class='bp-d-1234abcd bp-d-1234abcd-1'>generated</span> rest</p></body></html>";
            var studio = OpenDesignOnlyGuide( source, "show-formatting", UiText.DirectFormattingRequiresDesign );
            var book = studio.Session.Project.After!;
            var baseline = Snapshot( book );
            Execute( studio, "show-formatting" );
            var marked = DirectFormattingRuns( studio );
            Check( studio.State.ShowDirectFormatting && MenuChecked( studio, "show-formatting" ) && marked.SequenceEqual( [ "local", "generated" ] ),
                "Direct formatting marks did not underline exactly the directly formatted text: " + string.Join( ", ", marked ) );
            var statuses = studio.Views[ BookSide.Revision ].DesignBlocks
                .OrderBy( entry => entry.Key.Index )
                .Select( entry => EditableDesignParagraph.DisplayOf( entry.Value ) is { } display ? AutomationProperties.GetItemStatus( display ) : null )
                .ToArray();
            Check( statuses.SequenceEqual( [ null, UiText.Format( UiText.DirectFormattingRanges, 1 ), UiText.Format( UiText.DirectFormattingRanges, 1 ) ] ),
                "Assistive technology did not hear which paragraphs carry direct formatting" );
            Execute( studio, "show-formatting" );
            Check( !studio.State.ShowDirectFormatting && DirectFormattingRuns( studio ).Length == 0, "Turning the marks off left them drawn" );
            Check( Preserved( book, baseline ) && !studio.Session.HasDrafts && !studio.Session.CanUndo && book.GetDocumentSource( "book.xhtml" ) == source,
                "Direct formatting marks changed the book or its history" );
            studio.CloseTestSession();
        } );

        Test( "Deferred Design paragraphs adopt current guide preferences when first realized",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = GuideBook();
            var count = studio.Options.Design.VirtualizationThreshold + 20;
            var body = string.Concat( Enumerable.Range( 0, count ).Select( index => $"<p id='guide-{index}'>One two&#xA0;three</p>" ) );
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Guides</title></head><body>" + body + "</body></html>";
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-design" );
            var pane = studio.Views[ BookSide.Revision ];
            Check( pane.DesignFlow!.DeferredBlocks.Any( block => block.Child is null ) );
            Execute( studio, "whitespace", "formatting-marks" );
            Check( pane.TryGetDesignBlock( ( "book.xhtml", count - 1 ), out var block ) && block is EditableDesignParagraph );
            var paragraph = ( EditableDesignParagraph ) block!;
            Check( ( ( DesignTextBlock ) paragraph.Display ).Guides is { Whitespace: true, Formatting: true }
                && ( ( DesignParagraphTextBox ) paragraph.Editor ).Guides is { Whitespace: true, Formatting: true } );
            Check( !studio.Session.HasDrafts && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
            studio.CloseTestSession();
        } );
    }

    private static void PaintGuideControl( Control control )
    {
        control.UpdateLayout();
        using var bitmap = new RenderTargetBitmap( new PixelSize( 1200, 400 ), new Vector( 96, 96 ) );
        bitmap.Render( control );
    }

    private static EditableDesignParagraph GuideParagraph( StudioWindow studio ) => ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks
        .Single( item => item.Value.Tag is DocumentLocation { ElementId: "guides" } ).Value;

    private Book GuideBook()
    {
        var book = LinkBook();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Guides</title></head><body>" +
            "<p id='guides'>Č😀 <em>one&#xA0;two</em>\tsoft&#xAD;word\nnext</p><p>Other paragraph</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return book;
    }
}
