namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Issue #737 (WIN19-012, "Align corresponding passages"): "Highlight both ranges, represent gaps and avoid pairing unrelated passages."
/// The comparison's own tests hold which passages belong together; these hold what the two panes show of it.
/// </summary>
public sealed partial class SynchronizationChecks
{
    private const string NewPassage = "A wholly new passage was put here by the editor of the second edition.";

    private static string NumberedPassage( int index ) => $"<p>Paragraph {index}: Enough text to place the target beyond the initial viewport.</p>";

    /// <summary>Two passages put in after the fifth, the thirtieth left out, two words left out of the tenth and a passage at the end of the book.</summary>
    private StudioWindow OpenPassageComparison()
    {
        var studio = OpenNavigationComparison(
            ( "second.xhtml", NumberedPassage( 5 ), NumberedPassage( 5 ) + $"<p>{NewPassage}</p><p>Whoever reads it has to decide about it.</p>" ),
            ( "second.xhtml", NumberedPassage( 10 ), NumberedPassage( 10 ).Replace( " the target", "" ) ),
            ( "second.xhtml", NumberedPassage( 30 ), "" ),
            ( "second.xhtml", "</body>", "<p>Nobody had expected these closing words.</p></body>" ) );
        Execute( studio, "view-design", "sync-books", "entire-epub" );
        studio.UpdateLayout();
        return studio;
    }

    private static DocumentFlowPanel Flow( StudioWindow studio, BookSide side ) => studio.Views[ side ].DesignFlow!;

    private static Control PassageBlock( StudioWindow studio, BookSide side, string start )
    {
        var book = side == BookSide.Original ? studio.Session.Project.Before! : studio.Session.Project.After!;
        var draft = studio.Session.Buffers.SingleOrDefault( buffer => buffer.Side == side && buffer.Path == "second.xhtml" )?.Draft;
        using var model = new DesignDocument( draft ?? book.GetDocumentSource( "second.xhtml" ), book, "second.xhtml" );
        var index = model.Blocks.ToList().FindIndex( passage => passage.TextContent.StartsWith( start, StringComparison.Ordinal ) );
        Assert.True( studio.Views[ side ].TryGetLaidOutDesignBlock( ( "second.xhtml", index ), out var block ), $"{side} has no passage {start}" );
        return block;
    }

    // #737, "represent gaps": the pane that lacks passages has a line between the two that are there, and the one that lacks words a mark
    // between its neighbours. Before this issue the other pane showed nothing at all. Uniform typography (#352) leaves room for the missing
    // passages so that equal lines stay level; the line stands in that room.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Each pane shows where it lacks passages and words that the other one has" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void PanesShowGaps( bool uniform )
    {
        var studio = OpenPassageComparison();
        if ( uniform )
        {
            Execute( studio, "uniform-typography" );
            WaitForUi( () =>
            {
                studio.UpdateLayout();
                return new[]
                {
                    "Paragraph 5:", "Paragraph 6:", "Paragraph 29:", "Paragraph 31:", "Target inline anchor"
                }.All( passage =>
                    Math.Abs( Bounds( BookSide.Original, passage ).Top - Bounds( BookSide.Revision, passage ).Top ) < 1 );
            } );
        }

        Assert.Equal( [ 2, 1 ], Flow( studio, BookSide.Original ).ComparisonGaps.Select( gap => gap.Gap.Passages ) );
        Assert.Equal( [ 0, 1 ], Flow( studio, BookSide.Revision ).ComparisonGaps.Select( gap => gap.Gap.Passages ) );
        AssertBetween( BookSide.Original, 0, "Paragraph 5:", "Paragraph 6:" );
        AssertBetween( BookSide.Revision, 1, "Paragraph 29:", "Paragraph 31:" );

        SelectChange( studio, 2 );
        SaveCapture( studio, uniform ? "win19-737-passage-gaps-uniform.png" : "win19-737-passage-gaps.png" );

        // Nothing follows the last passage of the book.
        var last = Position( BookSide.Original, 1 );
        Assert.True( last.Top > Bounds( BookSide.Original, "Target inline anchor" ).Bottom, $"The gap at the end stands at {last.Top}" );

        // The words are missing between "place" and "beyond" of the tenth passage.
        var words = Flow( studio, BookSide.Revision ).ComparisonGaps[ 0 ];
        Assert.Equal( "Paragraph 10: Enough text to place".Length, words.TextOffset );
        Assert.True( Bounds( BookSide.Revision, "Paragraph 10:" ).Contains( new Point( Position( BookSide.Revision, 0 ).Column!.Value, Position( BookSide.Revision, 0 ).Top + 1 ) ) );
        return;

        void AssertBetween( BookSide side, int gap, string before, string after )
        {
            var top = Position( side, gap ).Top;
            var ( above, below ) = ( Bounds( side, before ).Bottom, Bounds( side, after ).Top );
            Assert.True( top > above && top < below, $"{side}: the gap stands at {top}, not between {above} and {below}" );
        }

        PrintedBreakPosition Position( BookSide side, int gap ) => Flow( studio, side ).GapPosition( Flow( studio, side ).ComparisonGaps[ gap ] )!.Value;

        Rect Bounds( BookSide side, string passage )
        {
            var block = PassageBlock( studio, side, passage );
            return new( block.TranslatePoint( default, Flow( studio, side ) )!.Value, block.Bounds.Size );
        }
    }

    // #737 with #328 ("show-ocr-diffs"): the gaps are difference marks like the colored words, so they are hidden with them. They are drawn
    // over the same layout, which therefore keeps its height.
    [ AvaloniaFact( DisplayName = "The gaps are hidden with the difference marks and never change the layout" ) ]
    public void GapsAreHiddenWithDifferences()
    {
        var studio = OpenPassageComparison();
        var height = Flow( studio, BookSide.Original ).Bounds.Height;
        Execute( studio, "show-ocr-diffs" );
        studio.UpdateLayout();
        Assert.All( [ BookSide.Original, BookSide.Revision ], side => Assert.Empty( Flow( studio, side ).ComparisonGaps ) );
        Assert.Equal( height, Flow( studio, BookSide.Original ).Bounds.Height, 1.0 );
    }

    // #737, "Highlight both ranges": with independent positions only the pane that leads showed the selected difference. Now both do, and
    // the other pane still keeps its own position ("Manual synchronization: keep independent positions").
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A selected difference is marked in both panes, also when they keep independent positions" ) ]
    public void SelectedDifferenceIsMarkedInBothPanes()
    {
        var studio = OpenPassageComparison();
        Execute( studio, "sync-manual" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        var offset = studio.Views[ BookSide.Original ].DesignScroll!.Offset;

        SelectChange( studio, 0 );
        Assert.Equal( ( PassageBlock( studio, BookSide.Revision, NewPassage ), PassageBlock( studio, BookSide.Revision, "Whoever reads" ), null ), Marked( BookSide.Revision ) );
        Assert.Equal( ( null, null, Flow( studio, BookSide.Original ).ComparisonGaps[ 0 ] ), Marked( BookSide.Original ) );
        SaveCapture( studio, "win19-737-passage-gap-selected.png" );

        SelectChange( studio, 2 );
        Assert.Equal( ( null, null, Flow( studio, BookSide.Revision ).ComparisonGaps[ 1 ] ), Marked( BookSide.Revision ) );
        var removed = PassageBlock( studio, BookSide.Original, "Paragraph 30:" );
        Assert.Equal( ( removed, removed, null ), Marked( BookSide.Original ) );
        Assert.Equal( offset, studio.Views[ BookSide.Original ].DesignScroll!.Offset );
        return;

        ( Control? First, Control? Last, FlowComparisonGap? Gap ) Marked( BookSide side )
        {
            var flow = Flow( studio, side );
            return ( flow.SelectedChangeBlock, flow.SelectedChangeEnd, flow.SelectedGap );
        }
    }
}
