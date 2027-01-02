using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

// The passage a page shows, found again in a print with other pages.
public sealed partial class PrintModelSuite
{
    // Issue #757 ("Change margins, font, ruler units and page spread. Preserve the current passage"). A long paragraph takes more pages in
    // a larger font: its third page of four holds the text of the fifth of eight then, and not of the third. The pages around it are its own.
    [ Theory ]
    [ InlineData( 4, 2, 8, 4 ) ]
    [ InlineData( 8, 5, 4, 2 ) ]
    [ InlineData( 3, 2, 3, 2 ) ]
    [ InlineData( 2, 1, 1, 0 ) ]
    [ InlineData( 1, 0, 3, 0 ) ]
    public void KeepsTheDepthInALongParagraph( int before, int page, int after, int found )
    {
        var position = PrintOfParagraph( before ).PositionAt( page + 1 );

        Assert.Equal( found + 1, PrintOfParagraph( after ).PageFor( position ) );
        Assert.Equal( page + 1, PrintOfParagraph( before ).PageFor( position ) );
    }

    /// <summary>A print whose middle paragraph stands on the stated count of pages, between a page before and one after it.</summary>
    private static PrintArtifacts PrintOfParagraph( int pages )
    {
        PrintPosition paragraph = new( "chapter.xhtml", "long" );
        return PrintOfPages( pages + 2 ) with
        {
            PageSources = [ [ new( "chapter.xhtml", "before" ) ], .. Enumerable.Repeat( ImmutableArray.Create( paragraph ), pages ), [ new( "chapter.xhtml", "after" ) ] ]
        };
    }
}
