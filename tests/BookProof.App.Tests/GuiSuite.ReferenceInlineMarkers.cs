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
    private StudioWindow OpenLocatorSplit( ReferenceSystemLibrary? library = null )
    {
        var studio = OpenRevisionSource( LocatorLines );
        studio.Session.ChangeReferences( studio.Session.Project.References, library ?? LocatorLibrary() );
        Execute( studio, "view-split" );
        return studio;
    }

    /// <summary>The label lines and ticks Code and Design drew in a fresh frame, after the labels' maps were built.</summary>
    private static ( string[] Code, int CodeTicks, string[] Design, int DesignTicks ) DrawnReferenceLabels( StudioWindow studio )
    {
        Pump( studio.WhenIdleAsync() );
        RenderFrame( studio );
        var pane = studio.Views[ BookSide.Revision ];
        var code = studio.CodeView.Tools.Single( tools => ReferenceEquals( tools.Key, pane.Editors[ "book.xhtml" ] ) ).Value.Labels;
        var design = pane.DesignFlow!;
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
        Check( studio.ReferenceInlineVisible && !studio.ReferenceStatusVisible && session.HistoryCount == history, "The choice was not kept apart from the status bar choice or added an Undo step" );
        Check( ReadingLayout( studio ) == layout, $"Drawing the labels moved text, blocks or the selection: {layout} became {ReadingLayout( studio )}" );

        // A draft's offsets are not the committed text: its labels are hidden at once and return when the draft is taken back.
        var buffer = RewriteDraft( studio, "book.xhtml", "science", "study" );
        CheckReferenceLabels( studio, [], 0, "A draft kept the committed text's labels" );
        session.UpdateDraft( buffer, buffer.Baseline );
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
        Check( !studio.ReferenceInlineVisible );
        Pump( studio.LoadProjectLiveAsync( chosen ) );
        Execute( studio, "view-split" );
        CheckReferenceLabels( studio, LocatorLabelLines, 4, "The reopened project did not draw the chosen labels" );
        studio.CloseTestSession();
    } );

    // Issue #686 ("inline Design/Code markers"; captures await a person's approval): the labels beside the text in Code and in the
    // Design margin, with an uncertain place marked, in every application theme.
    private void CaptureReferenceInlineMarkers() => Test( "Inline reference labels render beside the Code line and in the Design margin in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Inline reference label captures need a capture report." );
        var library = LocatorLibrary();
        var studio = OpenLocatorSplit( library with
        {
            Coordinates = [ .. library.Coordinates, SecondA341() ]
        } );
        ChooseInlineLabels( studio, true );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            CheckReferenceLabels( studio, [ "A19 · B33", "A341?", "B274" ], 4, "The labels were not drawn in the " + theme + " theme" );
            report.Add( studio, "reference-inline-labels-" + theme, "panel", theme );
        }

        studio.CloseTestSession();
    } );
}
