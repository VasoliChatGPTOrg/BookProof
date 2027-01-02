namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Issue #738 (WIN19-013): "Scroll from either side with unequal fonts, wrapping and an inserted page. Corresponding passages stay in view.
/// Unlock one pane and verify independent scrolling. Relock without feedback loops or jumping to the start."
/// </summary>
public sealed partial class SynchronizationChecks
{
    /// <summary>How many pixels a reader turns the wheel between two looks at the other pane.</summary>
    private const int LinkedScrollStep = 60;

    /// <summary>How much of a passage counts as shown by the pane that the reader scrolls.</summary>
    private const double PassageInView = 6;

    /// <summary>
    /// The navigation book and a revision with a page of twelve passages after the twentieth one, in letters one and a half times as large and
    /// a pane of another width, so that no passage has the same height in both.
    /// </summary>
    private StudioWindow OpenLinkedPassages()
    {
        var page = string.Concat( Enumerable.Range( 1, 12 ).Select( index => $"<p>Nobody had written line{index} before the second edition came out in spring, and no reader had asked for it.</p>" ) );
        var studio = OpenNavigationComparison(
            ( "second.xhtml", NumberedPassage( 20 ), NumberedPassage( 20 ) + page ),
            ( "second.xhtml", "<body>", "<body style='font-size:1.5em'>" ) );
        studio.State.SmoothSync = false;
        studio.State.TwoWayPaneWeights = [ 3, 2 ];
        Execute( studio, "two-way", "view-design", "sync-books", "sync-locked", "entire-epub" );
        studio.UpdateLayout();
        return studio;
    }

    private static ScrollViewer DesignScroll( StudioWindow studio, BookSide side ) => studio.Views[ side ].DesignScroll!;

    private static BookSide Other( BookSide side ) => side == BookSide.Original ? BookSide.Revision : BookSide.Original;

    /// <summary>Scrolls a pane as a reader does and waits for the other one.</summary>
    private static void ScrollPane( StudioWindow studio, BookSide side, double offset )
    {
        var scroll = DesignScroll( studio, side );
        WheelOver( studio, scroll );
        scroll.Offset = new( 0, offset );
        SettleSynchronization( studio );
    }

    /// <summary>The passages of which a pane shows more than a height, by their text.</summary>
    private static string[] PassagesInView( StudioWindow studio, BookSide side, double height = 0 )
    {
        var scroll = DesignScroll( studio, side );
        return [ .. studio.Views[ side ].DesignBlocks
            .Select( block => ( Location: ( DocumentLocation ) block.Value.Tag!, Top: block.Value.TranslatePoint( default, scroll )?.Y, block.Value.Bounds.Height ) )
            .Where( block => block.Top is { } top && top < scroll.Viewport.Height && top + block.Height > height )
            .OrderBy( block => block.Top )
            .Select( block => studio.Views[ side ].SourceModel( studio.Session.Open( side, block.Location.Path ), studio.Session.BookFor( side ) ).Blocks[ block.Location.BlockIndex!.Value ].TextContent ) ];
    }

    // #738, "Scroll from either side". Before this issue the original went up and down with every passage of the inserted page that the
    // revision scrolled through, and it stood still while the revision passed the empty rest of a sheet and then jumped to the next one.
    // Only the original can skip something: the page that it does not have.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Scrolling either pane keeps the same passage in view in the other one, with larger letters and an inserted page" ) ]
    [ InlineData( BookSide.Original ) ]
    [ InlineData( BookSide.Revision ) ]
    public void LinkedPanesShowSamePassages( BookSide reader )
    {
        var studio = OpenLinkedPassages();
        var other = Other( reader );
        var leader = DesignScroll( studio, reader );
        var counterparts = studio.Session.BookFor( other )!.GetDocumentSource( "second.xhtml" );
        var previous = 0d;
        var compared = 0;
        for ( var offset = 0d; offset < leader.ScrollBarMaximum.Y; offset += LinkedScrollStep )
        {
            ScrollPane( studio, reader, offset );
            Assert.Equal( offset, leader.Offset.Y, .5 );
            var follower = DesignScroll( studio, other ).Offset.Y;
            Assert.True( follower >= previous - 1, $"At {offset} of the {reader} the {other} went back from {previous:0} to {follower:0}" );
            Assert.True( reader == BookSide.Original || follower - previous < 3 * LinkedScrollStep, $"At {offset} of the {reader} the {other} jumped from {previous:0} to {follower:0}" );
            previous = follower;
            if ( PassagesInView( studio, reader, PassageInView ) is not [ { Length: > 0 } passage, .. ] || !counterparts.Contains( passage, StringComparison.Ordinal ) )
                continue;
            Assert.True( PassagesInView( studio, other ).Contains( passage ), $"At {offset} of the {reader} the {other} does not show: {passage}" );
            compared ++;
        }

        Assert.True( compared > 30, $"Only {compared} places had a passage of both texts" );
        SaveCapture( studio, $"win19-738-linked-passages-{reader}.png" );
    }

    // #738, "Unlock one pane and verify independent scrolling. Relock without feedback loops or jumping to the start."
    [ AvaloniaFact( DisplayName = "Unlocked panes scroll alone and locked ones go on from their places without echoes" ) ]
    public void RelockedPanesGoOn()
    {
        var studio = OpenLinkedPassages();
        ScrollPane( studio, BookSide.Revision, 1500 );
        Assert.True( DesignScroll( studio, BookSide.Original ).Offset.Y > 300 );

        Execute( studio, "sync-manual" );
        var revision = DesignScroll( studio, BookSide.Revision ).Offset.Y;
        ScrollPane( studio, BookSide.Original, 200 );
        Assert.Equal( ( 200, revision ), Offsets() );
        ScrollPane( studio, BookSide.Revision, 2600 );
        Assert.Equal( ( 200, 2600 ), Offsets() );

        // The lock itself moves nothing. The next movement of the reader brings the other pane to the passage in view.
        Execute( studio, "sync-locked" );
        SettleSynchronization( studio );
        Assert.Equal( ( 200, 2600 ), Offsets() );
        List<( BookSide Side, double Offset )> moves = [];
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            DesignScroll( studio, side ).ScrollChanged += ( _, _ ) => moves.Add( ( side, DesignScroll( studio, side ).Offset.Y ) );
        }

        DesignScroll( studio, BookSide.Revision ).Offset = new( 0, 2640 );
        SettleSynchronization( studio );
        PumpFramesFor( SmoothSyncCancelObservation );
        var ( original, _ ) = Offsets();
        Assert.Equal( [ ( BookSide.Revision, 2640 ), ( BookSide.Original, original ) ], moves );
        Assert.Contains( PassagesInView( studio, BookSide.Revision )[ 0 ], PassagesInView( studio, BookSide.Original ) );
        return;

        ( double Original, double Revision ) Offsets() => ( DesignScroll( studio, BookSide.Original ).Offset.Y, DesignScroll( studio, BookSide.Revision ).Offset.Y );
    }

    // #738 with #352 (uniform typography, "line-by-line reading"): both panes have the same rows, with empty ones beside the inserted page. The
    // other pane went to the passage after the page instead of showing the empty rows, so equal rows stood at different heights.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "With uniform typography the panes show the same rows, also beside an inserted page and a selected difference" ) ]
    [ InlineData( BookSide.Original ) ]
    [ InlineData( BookSide.Revision ) ]
    public void UniformPanesShowSameRows( BookSide reader )
    {
        var studio = OpenLinkedPassages();
        Execute( studio, "uniform-typography" );
        WaitForUi( () =>
        {
            studio.UpdateLayout();
            return studio.Views.SameRows && Math.Abs( Top( BookSide.Original ) - Top( BookSide.Revision ) ) < 1;
        } );
        for ( var offset = 0; offset < DesignScroll( studio, reader ).ScrollBarMaximum.Y - 200; offset += 3 * LinkedScrollStep )
        {
            ScrollPane( studio, reader, offset );
            Assert.Equal( offset, DesignScroll( studio, Other( reader ) ).Offset.Y, 1.0 );
        }

        SelectChange( studio, 0 );
        Assert.Equal( DesignScroll( studio, BookSide.Revision ).Offset.Y, DesignScroll( studio, BookSide.Original ).Offset.Y, 1.0 );
        Assert.StartsWith( "Nobody had written line1 ", PassagesInView( studio, BookSide.Revision )[ 0 ] );

        // The original shows nothing but empty rows here, so the mark of the gap stands where they begin (#737, "represent gaps").
        var ( scroll, flow ) = ( DesignScroll( studio, BookSide.Original ), Flow( studio, BookSide.Original ) );
        Assert.Empty( PassagesInView( studio, BookSide.Original ) );
        Assert.InRange( flow.GapPosition( flow.ComparisonGaps.Single() )!.Value.Top - scroll.Offset.Y, 1, scroll.Viewport.Height / 4 );
        SaveCapture( studio, $"win19-738-uniform-rows-{reader}.png" );
        return;

        double Top( BookSide side ) => PassageBlock( studio, side, "Paragraph 21:" ).TranslatePoint( default, Flow( studio, side ) )!.Value.Y;
    }
}
