using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // Issue #434 (responsive reading columns with automatic or manual count; preserve the semantic anchor across resize; no
    // clipping; no source mutation): the continuous flow sets the blocks in columns that read column by column within a band of
    // the viewport's height, the count follows the pane's width, a resize brings the block read at the top back there, and a
    // printed page break is drawn across its own column only, and a zoom change keeps the block read at the top.
    [ AvaloniaFact( DisplayName = "Reading columns follow the pane width automatically or by count, read column by column without overlap or clipping, keep the block at the top across a resize and leave the book unchanged" ) ]
    public void ReadingColumnsFlow()
    {
        var paragraphs = string.Concat( Enumerable.Range( 1, 60 ).Select( number => number == 45
            ? $"<p>Paragraph {number}: the printed page <span epub:type='pagebreak' role='doc-pagebreak' id='p45' aria-label='45'></span>turns here.</p>"
            : $"<p>Paragraph {number}: the reader follows this sentence across the columns of the page, line after line.</p>" ) );
        var studio = OpenRevisionSource( $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' lang='en'><head><title>Columns</title></head><body>{paragraphs}</body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        var probe = new ReadingColumnsProbe( studio );
        probe.Open( 0 );
        Assert.True( studio.State.Flow == DocumentFlow.Continuous, "Choosing columns did not show the continuous flow" );
        Assert.True( probe.Columns().Length >= 2, $"Automatic columns did not use the {probe.Flow.Bounds.Width} DIP pane: {probe.Columns().Length}" );
        probe.CheckLayout();
        SaveCapture( studio, "reading-columns-wide.png" );

        // A printed page break spans only the column of the paragraph that holds it, not the whole paper.
        var mark = probe.Flow.PrintedMarks.Single();
        var span = probe.Flow.BreakPosition( mark )!.Value;
        var item = probe.Placed( mark.Item );
        Assert.True( span is { Left: { } spanLeft, Right: { } spanRight } && Math.Abs( spanLeft - item.Left ) < .5 && Math.Abs( spanRight - item.Right ) < .5,
            $"The page break does not span its own column: {span.Left}-{span.Right} for {item}" );

        // A fixed count yields to a narrow pane, and a resize keeps the block that was read at the top of the viewport.
        probe.Choose( 3 );
        // The anchor opens a column band, so it is the first block in reading order at the top of the viewport.
        var anchor = probe.ReadFromBandStart( 20 );
        ResizeStudio( studio, 640 );
        probe.Settle();
        Assert.True( probe.Columns().Length < 3 && probe.AtTop( anchor ),
            $"A narrow pane kept three columns or lost the reader's place: {probe.Columns().Length} columns, offset {probe.Scroll.Offset.Y}, anchor at {probe.Placed( anchor ).Top}" );
        probe.CheckLayout();
        SaveCapture( studio, "reading-columns-narrow.png" );

        // A larger zoom reflows the columns and keeps the same block at the top of the viewport.
        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 140;
        probe.Settle();
        var scroll = probe.Scroll;
        var kept = probe.Blocks().Single( block => ( ( DocumentLocation ) block.Tag! ).BlockIndex == ( ( DocumentLocation ) anchor.Tag! ).BlockIndex );
        Assert.True( Math.Abs( scroll.Offset.Y - probe.Placed( kept ).Top ) < probe.Placed( kept ).Height,
            $"Zooming lost the reader's place: offset {scroll.Offset.Y}, block at {probe.Placed( kept ).Top}" );
        probe.CheckLayout();

        // #434, #646. Retain the same paragraph across consecutive reflows even when adjacent columns share its Y.
        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 110;
        probe.Settle();
        Assert.True( probe.AtTop( probe.Blocks()[ ( ( DocumentLocation ) anchor.Tag! ).BlockIndex!.Value ] ) );

        // #434. A real scroll replaces the restored paragraph before the next layout change.
        probe.Scroll.Offset = probe.Scroll.Offset.WithY( probe.Placed( probe.Blocks()[ 0 ] ).Top );
        probe.Settle();
        Assert.True( probe.AtTop( probe.Blocks()[ 0 ] ) );

        // One column restores the ordinary flow; the book never changed.
        Find<ComboBox>( studio, "ReadingColumnsField" ).SelectedIndex = 1;
        probe.Settle();
        Assert.True( probe.AtTop( probe.Blocks()[ 0 ] ) );
        Assert.True( probe.Columns().Length == 1 && Preserved( studio.Session.Project.After!, revision ), "One column did not restore the flow, or the book changed" );
        CloseFollowingBook( studio );
    }

    // Issue #434 (clean mode hides chrome with a transient reveal; no source mutation; reading position kept): clean screen
    // hides the ribbon, panels, tools, document tabs, pane headers and status bar, the top edge reveals the ribbon over the book until the pointer leaves it,
    // and Escape restores the workspace with the same panels, reading position and book.
    [ AvaloniaFact( DisplayName = "Clean screen hides the ribbon, panels and status bar, reveals the ribbon at the top edge and restores the workspace on Escape without moving the reading" ) ]
    public void CleanReadingScreen()
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-design", "workspace-reading" );
        ResizeStudio( studio, 1280 );
        var navigator = studio.LeftHost.IsVisible;
        var reading = studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision );

        Execute( studio, "reading-clean" );
        studio.UpdateLayout();
        Assert.True( studio is { CleanReading: true, Ribbon.IsVisible: false, LeftHost.IsVisible: false, InspectorHost.IsVisible: false, EditorMaximized: true, DocumentTabs.IsVisible: false }
            && studio.EditorHost.GetVisualDescendants().OfType<Border>().Where( border => border.Classes.Contains( "studio-source" ) ).All( header => !header.IsEffectivelyVisible ),
            "Clean screen kept the ribbon, a panel, the document tabs or a pane header" );
        var book = studio.Views[ BookSide.Revision ].DesignScroll!;
        Assert.True( book.TranslatePoint( default, studio )?.Y < 4, "The book does not start at the top of the clean screen: " + book.TranslatePoint( default, studio ) );
        SaveCapture( studio, "reading-clean.png" );

        // A reading scheme colors the canvas around the paper, so the clean screen is one reading surface.
        Execute( studio, "reading-sepia" );
        studio.UpdateLayout();
        Assert.True( studio.Views[ BookSide.Revision ].DesignScroll!.Background is ISolidColorBrush { Color: var canvas } && canvas == ( ( ISolidColorBrush ) studio.FindResource( "Studio.Document.SepiaCanvas" )! ).Color,
            "The sepia scheme did not color the canvas around the paper" );
        SaveCapture( studio, "reading-clean-sepia.png" );

        // The top edge reveals the ribbon over the book; moving down past it hides the ribbon again.
        studio.MouseMove( new Point( 300, 2 ) );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Assert.True( studio.CleanRibbonRevealed, "The top edge did not reveal the ribbon" );
        studio.MouseMove( new Point( 300, studio.Ribbon.Bounds.Bottom + 80 ) );
        Dispatcher.UIThread.RunJobs();
        Assert.False( studio.Ribbon.IsVisible, "The ribbon stayed after the pointer left it" );

        studio.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Assert.True( studio is { CleanReading: false, Ribbon.IsVisible: true, DocumentTabs.IsVisible: true, EditorMaximized: false } && studio.LeftHost.IsVisible == navigator,
            "Escape did not restore the ribbon and panels" );
        Assert.True( studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision ) == reading && Preserved( studio.Session.Project.After!, revision ),
            "Clean screen moved the reading or changed the book" );
        CloseFollowingBook( studio );
    }
}
