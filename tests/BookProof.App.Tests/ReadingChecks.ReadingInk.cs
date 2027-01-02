using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // Issue #439 ("Native mouse/touch/stylus strokes ..., brush presets ..., undo/erase by stroke, selection-mode
    // separation. Store ink relative to semantic block/range and normalized local coordinates; handle reflow, changed
    // anchors, orphaned strokes explicitly; ... no document edits"; "Test draw vs scroll/lookup, eraser hit testing,
    // zoom/rotation, restart"): while a drawing tool is on, dragging over a Design block adds one stroke anchored to
    // that block and selects nothing; the eraser removes the whole stroke under it; each is one Undo step; the strokes
    // are drawn again after reopening the project and never on a block whose text was rewritten; the book is unchanged.
    // #581: the Design surface owns the ink modes and their pointer interactions. Since the ink got a layer of its own over the page ("margin ink and
    // over-text"), the check asks that layer what it takes and shows, where it asked each block before.
    [ AvaloniaFact( DisplayName = "Ink is drawn on Design blocks with the pointer while a tool is on, erased whole, undone, restored with the project and never changes the book" ) ]
    public void ReadingInkChecks()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Ink</title></head><body><p>Kant writes about the beautiful.</p><p>The sublime follows.</p></body></html>";
        var studio = OpenRevisionSource( source );
        InkProbe ink = new( studio );
        var bytes = Snapshot( studio.Session.Project.After! );

        ShowDesign();

        Assert.True( new[] { "ink-pen", "ink-pencil", "ink-marker", "ink-eraser" }.All( id => studio.SearchCommandsFor( id ).Any( match => match.Id == id && match.DisabledReason is null ) ),
            "The ink tools are not searchable, available commands" );
        var history = studio.Session.HistoryCount;

        // Without a tool the pointer selects text and adds no ink.
        Drag( Blocks()[ 0 ], ( 0.1, 0.5 ), ( 0.6, 0.5 ) );
        Assert.True( studio.ActiveInkMode is null && studio.State.Ink.IsEmpty && !ink.Page.TakesInk && Blocks()[ 0 ].SelectedText.Length > 0, "Ink was added, or no text selected, while no drawing tool was on" );

        // With the pen on, a drag adds one stroke anchored to the block under it and changes no selection.
        Execute( studio, "ink-pen" );
        var selection = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection;
        Drag( Blocks()[ 0 ], ( 0.1, 0.9 ), ( 0.5, 0.9 ), ( 0.9, 0.9 ) );
        Assert.True( studio is { ActiveInkMode: DesignInkController.InkMode.Pen, State.Ink: [ { Tool: InkTool.Pen, Excerpt: "<p>Kant writes about the beautiful.</p>", Path: "book.xhtml", Points: [ { Y: > 0.8 and < 1 }, .., { X: > 0.8 and < 1 } ] } ] }
               && studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == DocumentSurfacesText.InkStrokeDrawn && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection == selection,
            "Dragging with the pen did not add one anchored stroke without selecting: " + studio.GlobalStatus.Text );
        Execute( studio, "ink-marker" );
        Drag( Blocks()[ 1 ], ( 0.05, 0.5 ), ( 0.6, 0.5 ) );
        Assert.True( studio.State.Ink is [ _, { Tool: InkTool.Marker, Excerpt: "<p>The sublime follows.</p>" } ] && studio.Session.HistoryCount == history + 2, "The marker did not add a stroke to the second block" );
        RenderFrame( studio );
        Assert.True( Shows( 1, 1 ) && ink.Page.StrokesDrawn == 2, "Design did not draw each stroke on its own block" );
        SaveCapture( studio, "reading-ink.png" );

        // The Annotations panel offers the tools and shows the active one pressed.
        Execute( studio, "panel-annotations" );
        Assert.True( Tools( "ink-marker" ) is [ var marker, .. ] && marker.Classes.Contains( "studio-panel-shown" ) && Tools( "ink-pen" ).All( tool => !tool.Classes.Contains( "studio-panel-shown" ) )
               && Tools( "ink-eraser" ).Length > 0 && Tools( "ink-pencil" ).Length > 0,
            "The Annotations panel does not offer the ink tools with the active one pressed" );
        SaveCapture( studio, "reading-ink-tools.png" );

        // The eraser takes the whole stroke under it and nothing elsewhere.
        Execute( studio, "ink-eraser" );
        Drag( Blocks()[ 0 ], ( 0.5, 0.15 ) );
        Assert.True( studio.State.Ink.Length == 2 && studio.GlobalStatus.Text == DocumentSurfacesText.InkNothingToErase, "The eraser removed a stroke it did not touch" );
        Drag( Blocks()[ 0 ], ( 0.3, 0.9 ) );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Marker } ] && studio.Session.HistoryCount == history + 3 && studio.GlobalStatus.Text == DocumentSurfacesText.InkStrokeErased && ink.On( Blocks()[ 0 ] ) == 0,
            "The eraser did not remove exactly the stroke under it" );
        Execute( studio, "ink-eraser", "undo" );
        RenderFrame( studio );
        Assert.True( studio.ActiveInkMode is null && Shows( 1, 1 ), "Undo did not bring the erased stroke back to its block" );

        // The strokes survive saving and reopening the project and are drawn on their blocks again.
        ReopenProject( studio, "ink.bookproof" );
        ShowDesign();
        Assert.True( Shows( 1, 1 ), "The ink did not survive reopening the project" );

        // A stroke whose block was rewritten is kept as an orphan and is not drawn over the new text.
        var buffer = RewriteDraft( studio, "book.xhtml", "The sublime follows.", "The sublime comes later." );
        Execute( studio, "view-code" );
        ShowDesign();
        Assert.True( Shows( 1, 0 ) && BlockInk.Read( studio.State.Ink, ( _, _ ) => buffer.Draft ).Single( block => block.Place.State == BookmarkState.Missing ).Strokes is [ { Tool: InkTool.Marker } ],
            "The stroke of a rewritten block was drawn over the new text or lost" );

        // #439 ("A list of orphaned strokes with a way to remove them"). The list of marks says what became of the text and is where the lost ink is removed.
        Execute( studio, "panel-annotations" );
        var list = Find<ListBox>( studio, "StudioAnnotations" );
        Assert.Equal( [ ( "Kant writes about the beautiful.", BookmarkState.Exact ), ( "The sublime follows.", BookmarkState.Missing ) ],
            list.Items.Cast<ViewChoice<BlockInk>>().Select( row => ( row.Value.Text, row.Value.Place.State ) ) );
        RenderFrame( studio );
        Assert.True( list.GetVisualDescendants().OfType<TextBlock>().First().TextLayout.TextLines[ 0 ].HasCollapsed, "The pane cuts the text of a mark off without an ellipsis" );
        list.SelectedIndex = 1;
        Execute( studio, "annotation-remove" );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Pen } ] && list.Items.Count == 1 );
        Assert.Equal( ControlsText.Format( ReadingText.InkRemoved, "The sublime follows." ), studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Assert.True( studio.State.Ink.Length == 2 && list.Items.Count == 2, "Undo did not bring the removed ink back to the list" );
        Assert.True( Preserved( studio.Session.Project.After!, bytes ), "Drawing or erasing changed the book" );
        studio.CloseTestSession();
        return;

        void ShowDesign()
        {
            Execute( studio, "view-design" );
            RenderFrame( studio );
        }

        bool Shows( int first, int second ) => studio.State.Ink.Length == 2 && Blocks() is [ var one, var two ] && ink.On( one ) == first && ink.On( two ) == second;

        DesignTextBlock[] Blocks() => RevisionDesignBlocks( studio );

        void Drag( DesignTextBlock block, params ( double X, double Y )[] path ) =>
            ink.Drag( [ .. path.Select( place => ink.InWindow( block, new( place.X * block.Bounds.Width, place.Y * block.Bounds.Height ) ) ) ] );

        Button[] Tools( string id ) => [ .. studio.Commands[ id ].OfType<Button>() ];
    }

    // #439 ("Store ink relative to semantic block/range and normalized local coordinates; handle reflow"; "margin ink and over-text"; "Test draw vs
    // scroll/lookup, ... zoom/rotation"). A zoom builds the whole page anew, and a narrower window wraps its lines elsewhere.
    [ AvaloniaFact( DisplayName = "Ink stays under its words and in its margin when the book is zoomed or its lines wrap elsewhere, and no paragraph opens for typing while a tool is on" ) ]
    public void InkStaysWithItsText()
    {
        const string words = "heavens";
        var studio = OpenTwoChapterRevision( Chapter( $"<p>Two things fill the mind with ever new and increasing admiration and awe, the more often and steadily we reflect upon them: the starry {words} above me and the moral law within me.</p>" ),
            Chapter( "<p>The second chapter.</p>" ) );
        InkProbe ink = new( studio );
        Execute( studio, "view-design", "continuous" );
        ClickDesignText( studio, ink.BlockOf( words ), "awe" );
        Assert.True( Typing(), "The click did not open the paragraph for typing" );
        Execute( studio, "ink-pen" );
        Assert.False( Typing(), "The pen left a paragraph open that it covers" );
        var line = ink.BoxOf( words );
        ink.Drag( ink.OnPage( new( line.Left, line.Bottom ) ),
            ink.OnPage( new( line.Center.X, line.Bottom ) ),
            ink.OnPage( new( line.Right, line.Bottom ) ) );
        var margin = ink.BoxOf( "second chapter" );
        var beside = ink.BlockOf( "second chapter" ).TranslatePoint( default, ink.Page )!.Value.X - 12;
        ink.Drag( ink.OnPage( new( beside, margin.Top ) ), ink.OnPage( new( beside, margin.Bottom ) ) );
        Assert.True( studio.State.Ink is [ { Path: "book.xhtml", Place.Edge: InkEdge.Text }, { Path: "second.xhtml", Place.Edge: InkEdge.Left } ],
            "The strokes do not belong to the words and the margin that they stand at" );
        CheckPlaces( "as drawn" );

        foreach ( var zoom in new[] { 160, 70, 100 } )
        {
            studio.ZoomSlider.Value = zoom;
            Execute( studio, "zoom-active" );
            CheckPlaces( $"at {zoom} %" );
        }

        ResizeStudio( studio, 900 );
        CheckPlaces( "in a narrow window" );
        studio.CloseTestSession();
        return;

        bool Typing() => studio.Views[ BookSide.Revision ].DesignBlocks.Any( block => block.Value is EditableDesignParagraph { Editor.IsVisible: true } );

        void CheckPlaces( string state )
        {
            RenderFrame( studio );
            Assert.False( Typing(), "A paragraph was opened for typing " + state );
            var box = ink.BoxOf( words );
            Assert.True( ink.Lines() is [ [ var from, .., var to ], [ var left, .. ] ] && ink.Page.StrokesDrawn == 2 && Near( from.X, box.Left ) && Near( to.X, box.Right ) && Near( from.Y, box.Bottom ) &&
                         left.X < ink.BlockOf( "second chapter" ).TranslatePoint( default, ink.Page )!.Value.X && Near( left.Y, ink.BoxOf( "second chapter" ).Top ),
                $"The ink left its place {state}: words {box}, {string.Join( "; ", ink.Lines().Select( points => string.Join( " → ", points ) ) )}" );
        }

        // A letter does not grow in whole pixels, and the space above a line grows with the line.
        static bool Near( double value, double expected ) => Math.Abs( value - expected ) <= 2.5;
    }

    // #439 ("brush presets/custom color/width"; "distinct pen and pencil icons, custom color and width, brush presets the user can edit"; "Mockup location: Annotations ·
    // Draw, color/thickness, eraser, Undo"). The approved V17 ribbon has the swatches, the thickness and the settings beside the tools.
    [ AvaloniaFact( DisplayName = "The Ink group of the Annotations ribbon and the ink settings show and change the brush of the tool in use, and the next stroke is drawn with it" ) ]
    public void InkBrushFields()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        InkProbe ink = new( studio );
        Execute( studio, "view-design", "workspace-reading", "ink-marker" );
        studio.Ribbon.SelectedItem = RibbonTab( studio, StudioRibbonTab.Annotations );
        studio.UpdateLayout();
        var width = Find<NumericUpDown>( studio, "InkWidthField" );
        Assert.True( width.Value == 14 && Chosen() is [], "The ribbon does not show the brush of the marker, whose color is none of the swatches" );
        ClickCommandButton( studio, "ink-color:green", StudioRibbonTab.Annotations );
        width.Value = 20;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( [ "ink-color:green" ], Chosen() );
        ink.Underline( "beautiful" );
        Execute( studio, "ink-pen" );
        Assert.True( width.Value == 2 && Chosen().Length == 0, "The ribbon does not show the brush of the pen" );

        var ( dialog, closing ) = OpenViewDialog<InkBrushDialog>( studio, "ink-settings" );
        Find<TextBox>( dialog, "InkColor" ).Text = "#0B8043";
        Dispatcher.UIThread.RunJobs();
        InvokeTextDialogButton( dialog, ControlsText.Save, closing );
        ink.Underline( "beautiful" );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Marker, Color: "#8DCBAA", Width: 20 }, { Tool: InkTool.Pen, Color: "#0B8043", Width: 2 } ],
            "The strokes were not drawn with the chosen brushes: " + string.Join( "; ", studio.State.Ink.Select( stroke => $"{stroke.Tool} {stroke.Color} {stroke.Width}" ) ) );
        CloseFollowingBook( studio );
        return;

        string[] Chosen() => [ .. studio.Commands.Where( command => command.Key.StartsWith( "ink-color:", StringComparison.Ordinal ) && command.Value.OfType<ToggleButton>().Any( swatch => swatch.IsChecked == true ) ).Select( command => command.Key ) ];
    }

    // #439 ("Mockup location: Annotations · Draw, color/thickness, eraser, Undo, clean toolbar"). #434 owns the clean screen, whose Escape stays the way out.
    [ AvaloniaFact( DisplayName = "The clean screen keeps the drawing tools in a corner, Escape puts the tool away before it leaves the screen, and hidden marks take no ink" ) ]
    public void CleanScreenInk()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        InkProbe ink = new( studio );
        Execute( studio, "view-design", "workspace-reading", "reading-clean" );
        RenderFrame( studio );
        var bar = studio.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( StudioClasses.CleanReadingBar ) && border.IsEffectivelyVisible );
        var tools = bar.GetVisualDescendants().OfType<Button>().ToArray();
        // #414 ("transient toolbar with pen/note/navigation and clear exit", "no permanent panel in clean mode") put the contents and the screens in front of them.
        Assert.Equal( [ "book-contents", "read-previous-screen", "read-next-screen", "annotations-show", "annotate-note", "ink-pen", "ink-pencil", "ink-marker", "ink-eraser", "reading-clean" ], Offered() );
        Assert.True( bar.Opacity < .5, "The bar does not stand back while nobody uses it" );
        Press( "ink-marker" );
        Assert.True( ink.Page.TakesInk && Pressed( "ink-marker" ) && bar is { IsPointerOver: true, Opacity: 1 } );
        ink.Strike( "beautiful" );
        Assert.True( studio.State.Ink is [ { Tool: InkTool.Marker } ] && ink.On( RevisionDesignBlocks( studio )[ 0 ] ) == 1 );
        Press( "undo" );
        Assert.True( studio.State.Ink.IsEmpty && ink.Page.TakesInk, "Undo of the bar did not take the stroke back, or it put the tool away" );
        // Undo builds the views again, and the bar goes on following its commands.
        Assert.True( tools.All( tool => studio.Commands[ ( string ) tool.Tag! ].Contains( tool ) ) );

        Escape();
        Assert.True( studio is { CleanReading: true, ActiveInkMode: null } && !ink.Page.TakesInk && !Pressed( "ink-marker" ), "The first Escape did not only put the tool away" );
        Escape();
        Assert.True( !studio.CleanReading && bar.GetVisualParent() is null, "The second Escape did not leave the clean screen" );

        // A tool shows the marks, because hidden marks would hide what it draws, and hiding them puts it away.
        Execute( studio, "annotations-show", "ink-pen" );
        Assert.True( studio.State.AnnotationDisplay.Shown && ink.Page.TakesInk );
        Execute( studio, "annotations-show" );
        Assert.True( !studio.State.AnnotationDisplay.Shown && studio.ActiveInkMode is null && !ink.Page.TakesInk );
        studio.CloseTestSession();
        return;

        // Undo waits for a change.
        string[] Offered() => [ .. tools.Where( tool => tool.IsEffectivelyEnabled ).Select( tool => ( string ) tool.Tag! ) ];

        Button Tool( string id ) => tools.Single( tool => ( string ) tool.Tag! == id );

        bool Pressed( string id ) => ( ( ToggleButton ) Tool( id ) ).IsChecked == true;

        void Press( string id )
        {
            var tool = Tool( id );
            var at = ink.InWindow( tool, new( tool.Bounds.Width / 2, tool.Bounds.Height / 2 ) );
            studio.MouseMove( at );
            ClickAt( studio, at );
            Pump( studio.WhenIdleAsync() );
        }

        void Escape()
        {
            KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
            Pump( studio.WhenIdleAsync() );
        }
    }

    // #439. A person approves the looks: the Ink group, ink over the text and in the margin beside the list of marks, the ink settings and the clean screen.
    internal void CaptureReadingInk( GuiCaptureReport report )
    {
        const string stars = "starry heavens above me";
        const string law = "moral law within me";
        var studio = OpenRevisionSource( Chapter(
            $"<h1>Conclusion</h1><p>Two things fill the mind with ever new and increasing admiration and awe, the more often and steadily we reflect upon them: the {stars} and the {law}.</p>" +
            "<p>I do not merely conjecture them and seek them as though obscured in darkness or in the transcendent region beyond my horizon: I see them before me.</p>" ) );
        InkProbe ink = new( studio );
        Execute( studio, "view-design", "workspace-reading", "panel-annotations", "ink-marker" );
        ink.Strike( stars );
        Execute( studio, "ink-pen" );
        ink.Underline( law );
        var margin = new Point( ink.BlockOf( law ).TranslatePoint( default, ink.Page )!.Value.X - 14, ink.BoxOf( "Two things" ).Top );
        Execute( studio, "ink-pencil" );
        ink.Drag( [ .. Enumerable.Range( 0, 25 ).Select( step => ink.OnPage( margin + new Point( - 6 * Math.Sin( step * Math.PI / 24 ), step * 3 ) ) ) ] );
        studio.Ribbon.SelectedItem = RibbonTab( studio, StudioRibbonTab.Annotations );
        CapturePane( report, studio, "reading-ink" );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( dialog, closing ) = OpenViewDialog<InkBrushDialog>( studio, "ink-settings" );
            CaptureAndCancel( report, dialog, closing, "ink-settings-" + theme, theme );
        }

        Execute( studio, "reading-clean" );
        CapturePane( report, studio, "reading-ink-clean" );
    }

    private static string Chapter( string body ) =>
        $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Reading</title></head><body>{body}</body></html>";

    /// <summary>The Design page of the Revision with its ink, for the pointer and for what the page shows (#439).</summary>
    internal sealed class InkProbe( StudioWindow studio )
    {
        /// <summary>The layer of the page as it is now; a zoom or another view builds a new one.</summary>
        internal InkLayer Page => studio.Views[ BookSide.Revision ].DesignFlow!.InkLayer;

        internal Point InWindow( Visual owner, Point place ) => owner.TranslatePoint( place, studio )!.Value;

        internal Point OnPage( Point place ) => InWindow( Page, place );

        internal void Drag( params Point[] path )
        {
            studio.MouseDown( path[ 0 ], MouseButton.Left );
            foreach ( var place in path.Skip( 1 ) )
            {
                studio.MouseMove( place, RawInputModifiers.LeftMouseButton );
            }

            studio.MouseUp( path[ ^ 1 ], MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Draws a line through words, one stroke on every line that they stand on.</summary>
        internal void Strike( string words )
        {
            foreach ( var box in BoxesOf( words ) )
            {
                Drag( OnPage( new( box.Left, box.Center.Y ) ), OnPage( new( box.Right, box.Center.Y ) ) );
            }
        }

        /// <summary>Draws a line under words, one stroke on every line that they stand on.</summary>
        internal void Underline( string words )
        {
            foreach ( var box in BoxesOf( words ) )
            {
                Drag( OnPage( box.BottomLeft ), OnPage( box.BottomRight ) );
            }
        }

        /// <summary>The points of every stroke that the page shows, on the page.</summary>
        internal Point[][] Lines() =>
        [
            .. Page.Drawn().Select( ink => ink.Stroke.Points.Select( point => new Point( ink.Frame.X + point.X * ink.Frame.Width, ink.Frame.Y + point.Y * ink.Frame.Height ) ).ToArray() )
        ];

        /// <summary>How many strokes stand on a block.</summary>
        internal int On( Visual block )
        {
            Rect box = new( block.TranslatePoint( default, Page )!.Value, block.Bounds.Size );
            return Lines().Count( line => line.All( box.Contains ) );
        }

        internal DesignTextBlock BlockOf( string words ) => RevisionDesignBlocks( studio ).Single( block => RenderedParagraphText( block ).Contains( words, StringComparison.Ordinal ) );

        /// <summary>The box of words that stand on one line, on the page.</summary>
        internal Rect BoxOf( string words ) => Assert.Single( BoxesOf( words ) );

        private Rect[] BoxesOf( string words )
        {
            var block = BlockOf( words );
            var origin = ( Vector ) block.TranslatePoint( new( block.Padding.Left, block.Padding.Top ), Page )!.Value;
            return [ .. block.TextLayout.HitTestTextRange( RenderedParagraphText( block ).IndexOf( words, StringComparison.Ordinal ), words.Length ).Select( box => box.Translate( origin ) ) ];
        }
    }
}
