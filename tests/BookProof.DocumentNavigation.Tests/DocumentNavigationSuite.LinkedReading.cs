using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.DocumentNavigation.Tests;

/// <summary>
/// Issue #738 (WIN19-013): "Scroll from either side with unequal fonts, wrapping and an inserted page. Corresponding passages stay in view."
/// A viewport names a block and the share of it above its top; these tests hold where the other text shows the same.
/// </summary>
public sealed partial class DocumentNavigationSuite
{
    private static string NumberedPassage( int index ) => $"Passage {index} tells what happened in the year {1800 + index * 7}, and why number{index} was remembered.";

    private static string[] NumberedPassages( int first, int count ) => [ .. Enumerable.Range( first, count ).Select( NumberedPassage ) ];

    /// <summary>A page put in after the sixth passage, the tenth one replaced by two others, and the thirteenth split in its middle.</summary>
    private static async Task<NavigationMap> LinkedTexts()
    {
        var inserted = Enumerable.Range( 1, 8 ).Select( index => $"Nobody had written line{index} before the second edition came out in spring." );
        string[] replacement = [ "A storm closed every road between both villages for weeks.", "Meanwhile our travellers waited at home, playing cards." ];
        var split = NumberedPassage( 13 ).Split( ", " );
        var original = NumberedPassages( 1, 15 );
        string[] revision = [ .. NumberedPassages( 1, 6 ),
            .. inserted,
            .. NumberedPassages( 7, 3 ),
            .. replacement,
            .. NumberedPassages( 11, 2 ),
            split[ 0 ] + ",",
            split[ 1 ],
            .. NumberedPassages( 14, 2 ) ];
        return MapBooks( await Passages( original ), await Passages( revision ) );

        static Task<Book> Passages( string[] texts ) => Html( string.Concat( texts.Select( text => $"<p>{text}</p>" ) ), name: "text.html" );
    }

    // #738. The bounces came from here: inside the inserted page the other text jumped between the end of one passage and its beginning with
    // every inserted passage, and after the first half of a split one it skipped the second half.
    [ Theory( DisplayName = "Reading on never moves the other text back, also beside inserted, replaced and split passages" ) ]
    [ InlineData( BookSide.Original, 15 ) ]
    [ InlineData( BookSide.Revision, 25 ) ]
    public async Task LinkedReadingMovesOneWay( BookSide reader, int passages )
    {
        using var map = await LinkedTexts();
        var other = reader == BookSide.Original ? BookSide.Revision : BookSide.Original;
        var previous = - 1.0;
        for ( var step = 0; step <= passages * 10; step ++ )
        {
            var block = Math.Min( step / 10, passages - 1 );
            var share = step / 10.0 - block;
            var target = map.MapReading( new( new( reader, "text.html" )
            {
                BlockIndex = block
            }, share ), other );
            var place = target!.Location.BlockIndex!.Value + ( target.Share ?? share );
            Assert.True( place >= previous - 1e-9, $"From block {block} and {share:0.0} the other text went back from {previous:0.00} to {place:0.00}" );
            previous = place;
        }

        Assert.Equal( other == BookSide.Original ? 15 : 25, previous, 1e-6 );
    }

    [ Theory( DisplayName = "A viewport's place has its counterpart in the other text" ) ]
    // #738, "Corresponding passages": the same passage at the same share, before and after the inserted page.
    [ InlineData( BookSide.Original, 3, .4, 3, null ) ]
    [ InlineData( BookSide.Original, 7, .4, 15, null ) ]
    [ InlineData( BookSide.Revision, 15, .4, 7, null ) ]
    // "an inserted page": the text without it waits below the passage before the page.
    [ InlineData( BookSide.Revision, 6, .5, 5, 1.0 ) ]
    [ InlineData( BookSide.Revision, 13, .5, 5, 1.0 ) ]
    // A replaced passage and its replacement begin and end together; half of the one is the boundary of the two that replaced it.
    [ InlineData( BookSide.Original, 9, 0, 17, 0.0 ) ]
    [ InlineData( BookSide.Revision, 18, .5, 9, .75 ) ]
    // A passage that is two in the other text is read through both of them.
    [ InlineData( BookSide.Original, 12, .25, 21, .5 ) ]
    [ InlineData( BookSide.Original, 12, .75, 22, .5 ) ]
    public async Task LinkedPlace( BookSide reader, int block, double share, int expected, double? expectedShare )
    {
        using var map = await LinkedTexts();
        var target = map.MapReading( new( new( reader, "text.html" )
        {
            BlockIndex = block
        }, share ), reader == BookSide.Original ? BookSide.Revision : BookSide.Original );
        Assert.Equal( expected, target!.Location.BlockIndex );
        if ( expectedShare is { } wanted )
        {
            Assert.Equal( wanted, target.Share!.Value, .15 );
        }
        else
        {
            Assert.True( target is { Share: null, Approximate: false } );
        }
    }

    // #738, "Corresponding passages stay in view": a viewport that begins in the empty rest of a sheet keeps its distance to the next passage. Beside
    // an inserted page the other text already waits below the passage before it.
    [ Theory( DisplayName = "The empty space above a passage goes with its counterpart" ) ]
    [ InlineData( 14, 6, null ) ]
    [ InlineData( 6, 5, 1.0 ) ]
    public async Task LinkedSpace( int block, int expected, double? expectedShare )
    {
        using var map = await LinkedTexts();
        var target = map.MapReading( new( new( BookSide.Revision, "text.html" )
        {
            BlockIndex = block
        } )
        {
            SpaceLeft = .75
        }, BookSide.Original );
        Assert.True( target is not null && target.Location.BlockIndex == expected && target.Share == expectedShare && target.SpaceLeft == ( expectedShare is null ? .75 : 0 ) );
    }

    // #738: a viewport of Code names a place inside the passage. The share of its line says nothing about the
    // passage, so Design gets the share of the place.
    [ Fact( DisplayName = "A place inside a passage gives the share of the passage before it" ) ]
    public async Task LinkedPlaceFromCode()
    {
        using var map = await LinkedTexts();
        var text = NumberedPassage( 8 );
        var target = map.MapReading( new( new( BookSide.Original, "text.html", TextOffset: text.Length / 2 )
        {
            BlockIndex = 7
        }, .9 ), BookSide.Revision );
        Assert.True( target is { Location.BlockIndex: 15 } );
        Assert.Equal( .5, target.Share!.Value, .05 );
        Assert.Equal( text.Length / 2, target.Location.TextOffset );
    }

    // #739, "Update matches, counts and linked positions": whoever types stands after the last word. The other text went on to the next passage
    // then, past the page that it does not have or past the passage that was just deleted.
    [ Fact( DisplayName = "A caret after the last word of a passage stays in that passage" ) ]
    public async Task LinkedEndOfPassage()
    {
        using var map = await LinkedTexts();
        ( int Passage, int Original, int Revision )[] places = [ ( 6, 5, 5 ), ( 9, 8, 16 ), ( 12, 11, 20 ), ( 15, 14, 24 ) ];
        foreach ( var ( passage, original, revision ) in places )
        {
            CheckEnd( passage, BookSide.Original, original, revision );
            CheckEnd( passage, BookSide.Revision, revision, original );
        }

        return;

        void CheckEnd( int passage, BookSide from, int block, int expected )
        {
            var end = NumberedPassage( passage ).Length;
            var target = map.Map( new( from, "text.html", TextOffset: end )
            {
                BlockIndex = block
            }, from == BookSide.Original ? BookSide.Revision : BookSide.Original );
            Assert.Equal( ( passage, expected, end, false ), ( passage, target!.Location.BlockIndex!.Value, target.Location.TextOffset, target.Approximate ) );
        }
    }
}
