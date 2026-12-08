using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #434 (responsive reading columns with automatic or manual count; preserve the semantic anchor across resize; no
    // clipping; no source mutation): the continuous flow sets the blocks in columns that read column by column within a band of
    // the viewport's height, the count follows the pane's width, a resize brings the block read at the top back there, and a
    // printed page break is drawn across its own column only, and a zoom change keeps the block read at the top.
    private void ReadingColumnsFlow() => Test( "Reading columns follow the pane width automatically or by count, read column by column without overlap or clipping, keep the block at the top across a resize and leave the book unchanged",
        () =>
    {
        var paragraphs = string.Concat( Enumerable.Range( 1, 60 ).Select( number => number == 45
            ? $"<p>Paragraph {number}: the printed page <span epub:type='pagebreak' role='doc-pagebreak' id='p45' aria-label='45'></span>turns here.</p>"
            : $"<p>Paragraph {number}: the reader follows this sentence across the columns of the page, line after line.</p>" ) );
        var studio = OpenRevisionSource( $"<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' lang='en'><head><title>Columns</title></head><body>{paragraphs}</body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-design", "workspace-reading" );
        ResizeStudio( studio, 1440 );
        Find<ComboBox>( studio, "ReadingColumnsField" ).SelectedIndex = 0;
        SettleColumns();
        Check( studio.State.Flow == DocumentFlow.Continuous, "Choosing columns did not show the continuous flow" );
        Check( Columns().Length >= 2, $"Automatic columns did not use the {Flow().Bounds.Width} DIP pane: {Columns().Length}" );
        CheckColumnLayout();
        SaveCapture( studio, "reading-columns-wide.png" );

        // A printed page break spans only the column of the paragraph that holds it, not the whole paper.
        var mark = Flow().PrintedMarks.Single();
        var span = Flow().BreakPosition( mark )!.Value;
        var item = Placed( mark.Item );
        Check( span is { Left: { } spanLeft, Right: { } spanRight } && Math.Abs( spanLeft - item.Left ) < .5 && Math.Abs( spanRight - item.Right ) < .5,
            $"The page break does not span its own column: {span.Left}-{span.Right} for {item}" );

        // A fixed count yields to a narrow pane, and a resize keeps the block that was read at the top of the viewport.
        Find<ComboBox>( studio, "ReadingColumnsField" ).SelectedIndex = 3;
        SettleColumns();
        var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
        // The anchor opens a column band, so it is the first block in reading order at the top of the viewport.
        var left = Columns().Min();
        var anchor = Blocks().Skip( 20 ).First( block => Math.Round( Placed( block ).Left ) == left );
        scroll.Offset = scroll.Offset.WithY( Placed( anchor ).Top );
        SettleColumns();
        Check( Math.Abs( scroll.Offset.Y - Placed( anchor ).Top ) < 1, "The test could not place the anchor block at the top" );
        ResizeStudio( studio, 640 );
        SettleColumns();
        Check( Columns().Length < 3 && Math.Abs( scroll.Offset.Y - Placed( anchor ).Top ) < 1,
            $"A narrow pane kept three columns or lost the reader's place: {Columns().Length} columns, offset {scroll.Offset.Y}, anchor at {Placed( anchor ).Top}" );
        CheckColumnLayout();
        SaveCapture( studio, "reading-columns-narrow.png" );

        // A larger zoom reflows the columns and keeps the same block at the top of the viewport.
        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 140;
        SettleColumns();
        scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
        var kept = Blocks().Single( block => ( ( DocumentLocation ) block.Tag! ).BlockIndex == ( ( DocumentLocation ) anchor.Tag! ).BlockIndex );
        Check( Math.Abs( scroll.Offset.Y - Placed( kept ).Top ) < Placed( kept ).Height,
            $"Zooming lost the reader's place: offset {scroll.Offset.Y}, block at {Placed( kept ).Top}" );
        CheckColumnLayout();

        // One column restores the ordinary flow; the book never changed.
        Find<ComboBox>( studio, "ReadingColumnsField" ).SelectedIndex = 1;
        SettleColumns();
        Check( Columns().Length == 1 && Preserved( studio.Session.Project.After!, revision ), "One column did not restore the flow, or the book changed" );
        CloseFollowingBook( studio );
        return;

        void SettleColumns()
        {
            for ( var pass = 0; pass < 3; pass ++ )
            {
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
            }
        }

        DocumentFlowPanel Flow() => ( DocumentFlowPanel ) studio.Views[ BookSide.Revision ].DesignScroll!.Content!;

        List<Control> Blocks() => [ .. studio.Views[ BookSide.Revision ].DesignBlocks
            .Where( entry => entry.Value.GetVisualAncestors().Contains( Flow() ) )
            .OrderBy( entry => entry.Key.Index )
            .Select( entry => entry.Value ) ];

        Rect Placed( Control block ) => new( block.TranslatePoint( default, Flow() ) ?? default, block.Bounds.Size );

        double[] Columns() => [ .. Blocks().Select( block => Math.Round( Placed( block ).Left ) ).Distinct() ];

        void CheckColumnLayout()
        {
            var placed = Blocks().Select( Placed ).ToArray();
            var width = Flow().Bounds.Width;
            for ( var index = 0; index < placed.Length; index ++ )
            {
                var bounds = placed[ index ];
                Check( bounds.Left >= 0 && bounds.Right <= width + .5, $"Block {index} is clipped: {bounds}" );
                Check( placed.Skip( index + 1 ).All( other => !other.Intersects( bounds.Deflate( 1 ) ) ), $"Block {index} overlaps another" );
                Check( index == 0 || bounds.Top > placed[ index - 1 ].Top || bounds.Left > placed[ index - 1 ].Left,
                    $"Block {index} does not follow block {index - 1} in reading order" );
            }
        }
    } );

    // Issue #434 (clean mode hides chrome with a transient reveal; no source mutation; reading position kept): clean screen
    // hides the ribbon, panels, tools, document tabs, pane headers and status bar, the top edge reveals the ribbon over the book until the pointer leaves it,
    // and Escape restores the workspace with the same panels, reading position and book.
    private void CleanReadingScreen() => Test( "Clean screen hides the ribbon, panels and status bar, reveals the ribbon at the top edge and restores the workspace on Escape without moving the reading",
        () =>
    {
        var studio = OpenRevisionSource( AnnotatedSource );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-design", "workspace-reading" );
        ResizeStudio( studio, 1280 );
        var navigator = studio.LeftHost.IsVisible;
        var reading = studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision );

        Execute( studio, "reading-clean" );
        studio.UpdateLayout();
        Check( studio is { CleanReading: true, Ribbon.IsVisible: false, LeftHost.IsVisible: false, InspectorHost.IsVisible: false, EditorMaximized: true, DocumentTabs.IsVisible: false }
            && studio.EditorHost.GetVisualDescendants().OfType<Border>().Where( border => border.Classes.Contains( "studio-source" ) ).All( header => !header.IsEffectivelyVisible ),
            "Clean screen kept the ribbon, a panel, the document tabs or a pane header" );
        var book = studio.Views[ BookSide.Revision ].DesignScroll!;
        Check( book.TranslatePoint( default, studio )?.Y < 4, "The book does not start at the top of the clean screen: " + book.TranslatePoint( default, studio ) );
        SaveCapture( studio, "reading-clean.png" );

        // A reading scheme colors the canvas around the paper, so the clean screen is one reading surface.
        Execute( studio, "reading-sepia" );
        studio.UpdateLayout();
        Check( studio.Views[ BookSide.Revision ].DesignScroll!.Background is ISolidColorBrush { Color: var canvas } && canvas == ( ( ISolidColorBrush ) studio.FindResource( "Studio.Document.SepiaCanvas" )! ).Color,
            "The sepia scheme did not color the canvas around the paper" );
        SaveCapture( studio, "reading-clean-sepia.png" );

        // The top edge reveals the ribbon over the book; moving down past it hides the ribbon again.
        studio.MouseMove( new Point( 300, 2 ) );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Check( studio.CleanRibbonRevealed, "The top edge did not reveal the ribbon" );
        studio.MouseMove( new Point( 300, studio.Ribbon.Bounds.Bottom + 80 ) );
        Dispatcher.UIThread.RunJobs();
        Check( !studio.Ribbon.IsVisible, "The ribbon stayed after the pointer left it" );

        studio.KeyPress( Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        Check( studio is { CleanReading: false, Ribbon.IsVisible: true, DocumentTabs.IsVisible: true, EditorMaximized: false } && studio.LeftHost.IsVisible == navigator,
            "Escape did not restore the ribbon and panels" );
        Check( studio.State.ReadingResources.GetValueOrDefault( BookSide.Revision ) == reading && Preserved( studio.Session.Project.After!, revision ),
            "Clean screen moved the reading or changed the book" );
        CloseFollowingBook( studio );
    } );
}
