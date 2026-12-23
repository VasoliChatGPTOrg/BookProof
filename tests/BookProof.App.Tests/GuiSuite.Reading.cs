namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected const string AnnotatedSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Notes</title></head><body><p>Kant writes about the beautiful and the sublime.</p></body></html>";

    private protected static void RenderFrame( StudioWindow studio )
    {
        studio.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        using ( studio.CaptureRenderedFrame() )
        {
        }
    }

    /// <summary>
    /// The Revision's continuous reading flow as the Design pane lays it out (#434), read by the column tests: its blocks in reading
    /// order, where each is placed, the columns they stand in, and the layout rules every columned flow keeps. A book whose pages
    /// progress from the right (#618) reads its columns from the right.
    /// </summary>
    private protected sealed class ReadingColumnsProbe( StudioWindow studio, bool rightToLeft = false )
    {
        internal DocumentFlowPanel Flow => ( DocumentFlowPanel ) studio.Views[ BookSide.Revision ].DesignScroll!.Content!;

        internal ScrollViewer Scroll => studio.Views[ BookSide.Revision ].DesignScroll!;

        /// <summary>Shows the Reading workspace's Design flow at 1440 DIP with the column choice at <paramref name="choice"/>.</summary>
        internal void Open( int choice )
        {
            Execute( studio, "view-design", "workspace-reading" );
            ResizeStudio( studio, 1440 );
            Choose( choice );
        }

        internal void Choose( int choice )
        {
            Find<ComboBox>( studio, "ReadingColumnsField" ).SelectedIndex = choice;
            Settle();
        }

        /// <summary>
        /// Scrolls a block that opens a column band to the top of the viewport and returns it: the first block, after
        /// <paramref name="skip"/>, in the band's first column, which is the leftmost or, from the right, the rightmost.
        /// </summary>
        internal Control ReadFromBandStart( int skip )
        {
            var first = rightToLeft ? Columns().Max() : Columns().Min();
            var anchor = Blocks().Skip( skip ).First( block => Math.Round( Placed( block ).Left ) == first );
            Scroll.Offset = Scroll.Offset.WithY( Placed( anchor ).Top );
            Settle();
            Assert.True( AtTop( anchor ), $"The test could not place the anchor block at the top: offset {Scroll.Offset.Y}, anchor at {Placed( anchor ).Top}" );
            return anchor;
        }

        internal bool AtTop( Control block ) => Math.Abs( Scroll.Offset.Y - Placed( block ).Top ) < 1;

        internal void Settle()
        {
            for ( var pass = 0; pass < 3; pass ++ )
            {
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
            }
        }

        /// <summary>The blocks in reading order. The chapters of the test books, book.xhtml and second.xhtml, stand in the order of their names.</summary>
        internal List<Control> Blocks() => [ .. studio.Views[ BookSide.Revision ].DesignBlocks
            .Where( entry => entry.Value.GetVisualAncestors().Contains( Flow ) )
            .OrderBy( entry => entry.Key.Path, StringComparer.Ordinal )
            .ThenBy( entry => entry.Key.Index )
            .Select( entry => entry.Value ) ];

        internal Rect Placed( Control block ) => new( block.TranslatePoint( default, Flow ) ?? default, block.Bounds.Size );

        /// <summary>The numbers of the blocks that the viewport shows whole, in reading order.</summary>
        internal int[] Whole() => [ .. Numbered().Where( block => block.Top >= Top - 1 && block.Bottom <= Bottom + 1 ).Select( block => block.Number ) ];

        /// <summary>The numbers of the blocks that an edge of the viewport cuts.</summary>
        internal int[] Cut() => [ .. Numbered().Where( block => Crosses( block.Top, block.Bottom ) ).Select( block => block.Number ) ];

        /// <summary>The lines of text of all blocks, from the top of each one to its bottom.</summary>
        internal ( double Top, double Bottom )[] Lines() => [ .. Blocks().SelectMany( block => block.GetSelfAndVisualDescendants().OfType<TextBlock>() ).SelectMany( text => TextLines.Of( text, Flow ) ) ];

        internal bool Crosses( double top, double bottom ) => top < Top - 1 && bottom > Top + 1 || top < Bottom - 1 && bottom > Bottom + 1;

        internal double Top => Scroll.Offset.Y;

        internal double Bottom => Top + Scroll.Viewport.Height;

        private IEnumerable<( int Number, double Top, double Bottom )> Numbered() => Blocks().Select( Placed ).Select( ( bounds, number ) => ( number, bounds.Top, bounds.Bottom ) );

        internal double[] Columns() => [ .. Blocks().Select( block => Math.Round( Placed( block ).Left ) ).Distinct() ];

        /// <summary>No block is clipped or overlaps another, and each follows the one before it down its column or in the next column of the page progression.</summary>
        internal void CheckLayout()
        {
            var placed = Blocks().Select( Placed ).ToArray();
            var width = Flow.Bounds.Width;
            for ( var index = 0; index < placed.Length; index ++ )
            {
                var bounds = placed[ index ];
                Assert.True( bounds.Left >= 0 && bounds.Right <= width + .5, $"Block {index} is clipped: {bounds}" );
                Assert.True( placed.Skip( index + 1 ).All( other => !other.Intersects( bounds.Deflate( 1 ) ) ), $"Block {index} overlaps another" );
                Assert.True( index == 0 || bounds.Top > placed[ index - 1 ].Top || ( rightToLeft ? bounds.Left < placed[ index - 1 ].Left : bounds.Left > placed[ index - 1 ].Left ),
                    $"Block {index} does not follow block {index - 1} in reading order" );
            }
        }
    }
}
