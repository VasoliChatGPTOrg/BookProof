namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The #608 fixture revision with each block on a source line of its own, so a Code line carries the labels of one passage.</summary>
    private static readonly string LocatorLines = LocatorSource.Replace( "<h1>", "\n<h1>", StringComparison.Ordinal ).Replace( "<p ", "\n<p ", StringComparison.Ordinal );

    /// <summary>The labels of the fixture as they are drawn, one line of labels per passage.</summary>
    private static readonly string[] LocatorLabelLines = [ "A19 · B33", "A341", "B274" ];

    /// <summary>A second, unplaced A341, which makes the placed one uncertain: the label no longer names one place.</summary>
    private static ReferenceCoordinate SecondA341() => new( Guid.NewGuid(), LocatorKantA.Id, new( [ "341" ] ) );

    /// <summary>The fixture revision on separate lines with its reference systems, in Split, so Code and Design show the same document.</summary>
    private StudioWindow OpenLocatorSplit( ReferenceSystemLibrary? library = null, string? source = null )
    {
        var studio = OpenRevisionSource( source ?? LocatorLines );
        studio.Session.ChangeReferences( studio.Session.Project.References, library ?? LocatorLibrary() );
        Execute( studio, "view-split" );
        return studio;
    }

    /// <summary>The fixture in Split with further coordinates in its library and the labels chosen, on the given source when one is given.</summary>
    private StudioWindow OpenLabelledLocatorSplit( string? source, params IEnumerable<ReferenceCoordinate> added )
    {
        var library = LocatorLibrary();
        var studio = OpenLocatorSplit( library with
        {
            Coordinates = [ .. library.Coordinates, .. added ]
        }, source );
        ChooseInlineLabels( studio, true );
        return studio;
    }

    /// <summary>The Code layer and the Design flow that draw the labels of the fixture document, after a fresh frame with the labels' maps built.</summary>
    private static ( SourceMarkLabels Code, DocumentFlowPanel Design ) ReferenceLabelViews( StudioWindow studio )
    {
        Pump( studio.WhenIdleAsync() );
        RenderFrame( studio );
        var pane = studio.Views[ BookSide.Revision ];
        return ( studio.CodeView.Tools.Single( tools => ReferenceEquals( tools.Key, pane.Editors[ "book.xhtml" ] ) ).Value.Labels, pane.DesignFlow! );
    }

    /// <summary>The label lines and ticks Code and Design drew in a fresh frame, after the labels' maps were built.</summary>
    private static ( string[] Code, int CodeTicks, string[] Design, int DesignTicks ) DrawnReferenceLabels( StudioWindow studio )
    {
        var ( code, design ) = ReferenceLabelViews( studio );
        return ( [ .. code.Drawn ], code.TicksDrawn, [ .. design.SourceMarkLabelsDrawn ], design.SourceMarkTicksDrawn );
    }

    private static void CheckReferenceLabels( StudioWindow studio, string[] lines, int ticks, string message )
    {
        var drawn = DrawnReferenceLabels( studio );
        Check( drawn.Code.SequenceEqual( lines ) && drawn.Design.SequenceEqual( lines ) && drawn.CodeTicks == ticks && drawn.DesignTicks == ticks,
            $"{message}: Code [{string.Join( " | ", drawn.Code )}] with {drawn.CodeTicks} ticks, Design [{string.Join( " | ", drawn.Design )}] with {drawn.DesignTicks} ticks" );
    }

    /// <summary>Chooses or clears the inline labels with the option of the reference locators dialog, which offers the present choice, and closes it.</summary>
    private static void ChooseInlineLabels( StudioWindow studio, bool shown ) => OfferedLocators( studio,
        offered =>
    {
        var dialog = new DialogViewWindow( new ReferenceLocatorDialog( UiText.ReferenceLocatorsTitle, offered ) );
        dialog.Show( studio );
        var option = Find<CheckBox>( dialog, "ReferenceLocatorInlineOption" );
        Check( option.IsChecked == !shown && Equals( option.Content, ReferenceUiText.ReferenceLocatorInlineOption ), "The dialog did not offer the present inline choice" );
        option.IsChecked = shown;
        dialog.Close();
        return null;
    } );

    /// <summary>Where the editor and the Design blocks stand and what is selected, which drawing labels must leave as it is.</summary>
    private static string ReadingLayout( StudioWindow studio )
    {
        var pane = studio.Views[ BookSide.Revision ];
        var editor = pane.Editors[ "book.xhtml" ];
        var view = editor.TextArea.TextView;
        var blocks = pane.DesignFlow!.Children.Select( child => child.Bounds.ToString() );
        return $"{editor.SelectionStart}+{editor.SelectionLength}@{editor.CaretOffset} {view.DocumentHeight} {editor.Bounds} {pane.DesignFlow.Bounds} {string.Join( ' ', blocks )}";
    }

    // Issue #686 ("inline Design/Code markers", transferred from #608 "display optional inline/status reference markers", whose record
    // says "no inline marker drawing in Code or Design") with the conditions agreed on #675 (comment 7893996397): "Keep offsets tied to
    // the correct revision and hide stale markers on draft edits. Test selection and layout unchanged, feature off". Nothing is drawn
    // until the reader chooses the labels in the reference locators dialog; then Code and Design draw one line of labels per passage and
    // a tick at each place without moving text, blocks or the selection and without an Undo step. A draft hides the labels of its
    // document until it is undone or applied, applied text moves them, edited references and Undo change them, and the choice is saved
    // with the project and cleared in the same dialog.
    private void ReferenceInlineMarkerChecks() => Test( "Reference labels are drawn beside the text in Code and Design only when chosen, leave layout and selection alone and are hidden for a draft",
        () =>
    {
        var studio = OpenLocatorSplit();
        var session = studio.Session;
        SelectRevisionCode( studio, "book.xhtml", LocatorLines.IndexOf( "transcendental aesthetic", StringComparison.Ordinal ), "transcendental aesthetic".Length );
        CheckReferenceLabels( studio, [], 0, "Labels were drawn before they were chosen" );
        var layout = ReadingLayout( studio );
        var history = session.HistoryCount;

        ChooseInlineLabels( studio, true );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The chosen labels were not drawn at their passages" );
        Check( ReferenceViewChoices.InlineVisible( session.Project ) && !ReferenceViewChoices.StatusVisible( session.Project ) && session.HistoryCount == history, "The choice was not kept apart from the status bar choice or added an Undo step" );
        Check( ReadingLayout( studio ) == layout, $"Drawing the labels moved text, blocks or the selection: {layout} became {ReadingLayout( studio )}" );

        // A draft's offsets are not the committed text: its labels are hidden at once and return when the draft is taken back.
        var buffer = RewriteDraft( studio, "book.xhtml", "science", "study" );
        CheckReferenceLabels( studio, [], 0, "A draft kept the committed text's labels" );
        session.UpdateDraft( buffer, buffer.Baseline );

        // Review of cb7ac93e7, finding 6: the Design preview still shows the draft's text here, in which the committed offsets are
        // other places; it shows no label rather than one inside a passage, until it is rendered from the committed text again.
        Check( studio.Views[ BookSide.Revision ].DesignFlow!.SourceMarks.All( mark => mark.TextOffset == 0 ), "The preview of a withdrawn draft placed the committed text's labels inside its passages" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The labels did not return with the committed text" );

        // Applied text moves the places: the labels follow the new revision, and its Undo brings the earlier places back.
        RewriteDraft( studio, "book.xhtml", "\n<p id='k2'>", "\n<p>A passage no edition numbers.</p>\n<p id='k2'>" );
        CheckReferenceLabels( studio, [], 0, "The draft of an inserted passage kept the labels" );
        Execute( studio, "apply-drafts" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The labels did not follow the applied revision" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( code.Document.GetLineByOffset( code.Text.IndexOf( "Of the paralogisms", StringComparison.Ordinal ) ).LineNumber == 5, "The applied passage is not on its own line" );
        Execute( studio, "undo" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The labels did not follow Undo of the applied revision" );

        // Edited references change the labels and their Undo restores them; an uncertain place keeps its mark.
        var library = session.Project.References;
        session.ChangeReferences( library, library with
        {
            Coordinates = [ .. library.Coordinates.Where( coordinate => coordinate.Scheme != LocatorKantB.Id ), SecondA341() ]
        } );
        CheckReferenceLabels( studio, [ "A19", "A341?" ], 2, "Edited references did not change the labels or lost the uncertain mark" );
        Execute( studio, "undo" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "Undo of the reference edit did not restore the labels" );

        // The choice is saved with the project, so a reopened project draws the labels without the dialog, and the dialog clears it.
        var chosen = Path.Combine( TempDirectory, "reference-inline-chosen.bookproof" );
        Pump( studio.SaveProjectToAsync( chosen ) );
        ChooseInlineLabels( studio, false );
        CheckReferenceLabels( studio, [], 0, "Cleared labels were still drawn" );
        Check( !ReferenceViewChoices.InlineVisible( studio.Session.Project ) );
        Pump( studio.LoadProjectLiveAsync( chosen ) );
        Execute( studio, "view-split" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The reopened project did not draw the chosen labels" );
        studio.CloseTestSession();
    } );

    /// <summary>The fixture with a section anchored by its ID, whose heading is written with an entity, on a line of its own.</summary>
    private static readonly string LocatorSectionLines = LocatorLines.Replace( "</body>", "\n<section id='sec'><h2>Kant &amp; Hume</h2></section></body>", StringComparison.Ordinal );

    /// <summary>Labels put on one passage so that, side by side, they are wider than the Code view.</summary>
    private const int CrowdedLabels = 16;

    private static string DescribeBounds( IEnumerable<Rect> bounds ) => string.Join( " | ", bounds );

    // Issue #686 ("inline Design/Code markers") with the condition agreed on #675 (comment 7893996397, "layout unchanged"), after the
    // review of cb7ac93e7 (findings 3, 4 and 7): labels are drawn only in free space beside their text. Protects that the labels of
    // a crowded Code line are cut short instead of covering the line, that the Design margin stacks them inside the strip left of the
    // text without touching a block, that a label anchored on a section stands at the section's first block in both views, and that
    // in reading columns the labels of a later column stay in the gap before it, out of the text of the column before. The margin
    // beside the page of Split holds the label of a four-digit page whole: the approval captures of 2026-12-22 showed "A3…" and "B2…".
    private void ReferenceInlineMarkerPlaceChecks() => Test( "Reference labels keep to the free space beside their text in a crowded Code line, the Design margin and reading columns",
        () =>
    {
        var studio = OpenLabelledLocatorSplit( LocatorSectionLines,
            [ Placed( LocatorKantA, "500", "sec", "Kant & Hume" ), .. Enumerable.Range( 1001, CrowdedLabels ).Select( page => Placed( LocatorKantA, $"{page}", "k2", "Of the paralogisms" ) ) ] );
        var ( code, design ) = ReferenceLabelViews( studio );
        var crowded = code.Drawn.Single( line => line.Contains( "A1001", StringComparison.Ordinal ) );
        Check( code.Drawn.Count == 4 && design.SourceMarkLabelsDrawn.SequenceEqual( code.Drawn ) && crowded.Split( SourceMark.Separator ).Length == CrowdedLabels + 1 && code.Drawn[ ^ 1 ] == "A500",
            $"Code and Design did not draw the same four label lines: [{string.Join( " | ", code.Drawn )}] and [{string.Join( " | ", design.SourceMarkLabelsDrawn )}]" );
        Check( design.SourceMarks.Single( mark => mark.Mark.Text == "A500" ) is { TextOffset: 0 } section && section.BlockTextLength == "Kant & Hume".Length,
            "The label of a section does not stand at the section's first block in Design" );

        var view = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].TextArea.TextView.Bounds.Width;
        Check( code.DrawnBounds.Count == 4 && code.DrawnBounds.All( label => label.Left >= 0 && label.Right <= view + .5 && label.Width <= view / 2 ),
            $"A Code label left the {view} DIP view or covered most of its line: {DescribeBounds( code.DrawnBounds )}" );

        var text = studio.Views[ BookSide.Revision ].DesignBlocks.Min( block => block.Value.TranslatePoint( default, design )!.Value.X );
        Check( design.SourceMarkLabelBounds.Count >= CrowdedLabels + 4 && design.SourceMarkLabelBounds.All( label => label.Left >= 0 && label.Right <= text ),
            $"A Design label left the margin before the text at {text}: {DescribeBounds( design.SourceMarkLabelBounds )}" );
        Check( design.SourceMarkLabelsCut == 0, $"{design.SourceMarkLabelsCut} of {design.SourceMarkLabelBounds.Count} labels were cut short in the margin before the text at {text}" );
        studio.CloseTestSession();

        var paragraphs = string.Concat( Enumerable.Range( 1, 60 ).Select( number => $"<p id='c{number}'>Paragraph {number}: the reader follows this sentence across the columns of the page, line after line.</p>" ) );
        var columns = OpenRevisionSource( $"<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Columns</title></head><body>{paragraphs}</body></html>" );
        int[] numbered = [ 1, 14, 27, 40, 53, 60 ];
        columns.Session.ChangeReferences( columns.Session.Project.References,
            LocatorLibrary() with
            {
                Coordinates = [ .. numbered.SelectMany( number => new[]
            {
                Placed( LocatorKantA, $"{100 + number}", $"c{number}", $"Paragraph {number}:" ),
                Placed( LocatorKantB, $"{200 + number}", $"c{number}", $"Paragraph {number}:" )
            } ) ]
            } );
        ReadingColumnsProbe probe = new( columns );
        probe.Open( 0 );
        ChooseInlineLabels( columns, true );
        Pump( columns.WhenIdleAsync() );
        probe.Settle();
        RenderFrame( columns );
        var placed = probe.Blocks().Select( probe.Placed ).ToArray();
        var labels = probe.Flow.SourceMarkLabelBounds;
        Check( probe.Columns().Length >= 2 && probe.Flow.SourceMarkLabelsDrawn.Count == numbered.Length && labels.Any( label => label.Left > probe.Columns().Min() ),
            $"The fixture did not draw labels in a later column: {probe.Columns().Length} columns, labels at {DescribeBounds( labels )}" );
        Check( labels.All( label => label.Left >= 0 && placed.All( block => !block.Intersects( label ) ) ),
            $"A label of a reading column was drawn over the text of a column: {DescribeBounds( labels.Where( label => placed.Any( block => block.Intersects( label ) ) ) )}" );
        columns.CloseTestSession();
    } );

    /// <summary>A short Hebrew passage that ends its source line and leaves the line room for a label, so the line's logical end is drawn at the left of the passage.</summary>
    private const string RightToLeftPassage = "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD";

    // Issue #686 ("inline Design/Code markers"), review correction in ef670fe11: where right-to-left text ends a Code line, the
    // line's logical end is drawn at the left of that text. The label still stands after everything the line draws, not over it.
    private void ReferenceInlineMarkerRightToLeftChecks() => Test( "Reference labels stand after right-to-left text that ends a Code line",
        () =>
    {
        var studio = OpenLabelledLocatorSplit( LocatorLines.Replace( "</body>", $"\n<p id='he' lang='he'>{RightToLeftPassage}\n</p></body>", StringComparison.Ordinal ),
            Placed( LocatorKantA, "700", "he", RightToLeftPassage ) );
        var ( code, _ ) = ReferenceLabelViews( studio );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var view = editor.TextArea.TextView;
        var line = view.GetOrConstructVisualLine( editor.Document.GetLineByOffset( editor.Document.Text.IndexOf( "id='he'", StringComparison.Ordinal ) ) );
        var text = line.TextLines[ 0 ];
        var drawnEnd = text.Start + text.WidthIncludingTrailingWhitespace - view.ScrollOffset.X;
        var passage = line.GetVisualColumn( editor.Document.Text.IndexOf( RightToLeftPassage, StringComparison.Ordinal ) - line.FirstDocumentLine.Offset );
        var firstLetter = line.GetTextLineVisualXPosition( text, passage );
        var lastLetter = line.GetTextLineVisualXPosition( text, passage + RightToLeftPassage.Length - 1 );
        Check( line.TextLines.Count == 1 && lastLetter < firstLetter,
            $"The fixture line does not draw its passage from right to left: the first letter is at {firstLetter} and the last at {lastLetter}" );

        var label = code.Drawn.Zip( code.DrawnBounds ).Single( drawn => drawn.First == "A700" ).Second;
        Check( label.Left >= drawnEnd && label.Right <= view.Bounds.Width + .5,
            $"The label at {label} does not stand after its line, which draws to {drawnEnd} in a {view.Bounds.Width} DIP view" );
        studio.CloseTestSession();
    } );

    // Issue #686 ("inline Design/Code markers"; captures await a person's approval): the labels beside the text in Code and in the
    // Design margin, with an uncertain place marked, in every application theme.
    private void CaptureReferenceInlineMarkers() => Test( "Inline reference labels render beside the Code line and in the Design margin in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Inline reference label captures need a capture report." );
        var studio = OpenLabelledLocatorSplit( null, SecondA341() );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            CheckReferenceLabels( studio, [ "A19 · B33", "A341?", "B274" ], 4, "The labels were not drawn in the " + theme + " theme" );
            report.Add( studio, "reference-inline-labels-" + theme, "panel", theme );
        }

        studio.CloseTestSession();
    } );
}
