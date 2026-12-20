using Xunit;

namespace Vipl.BookProof.Review.Tests;

// #650 and #667. Preserve the original CoreSuite.SplitComparison cases and assertions with their owner.
public sealed partial class ReviewSuite
{
    [ Fact( DisplayName = "Differently named and split chapters keep the semantic comparison exact while the source comparison lists each file in reading order" ) ]
    public async Task MatchesSplitChapters()
    {
        var whole = await ChapterBook( ( "one.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>\n<p>Second paragraph.</p>" ) );
        var split = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraph.</p>" ) );
        Assert.True( Compare( whole, split ).Changes.Count == 0, "Splitting and renaming a chapter created semantic changes" );
        var edited = await ChapterBook( ( "part-1.xhtml", "<h1>Title</h1>\n<p>First paragraph.</p>" ), ( "part-2.xhtml", "<p>Second paragraf.</p>" ) );
        var comparison = Compare( whole, edited );
        Assert.True( comparison.Changes.Count == 1
            && comparison.After.BlockAt( comparison.Changes[ 0 ].AfterStart )?.Document == "part-2.xhtml", "A change in a split chapter was not found once, in its own file" );
        var files = BookSourceComparison.Compare( whole, edited, ct: TestContext.Current.CancellationToken );
        CheckComparedFiles( files, [ ( "one.xhtml", "part-1.xhtml" ), ( null, "part-2.xhtml" ) ], "The source comparison did not list the split files by reading order: " );
    }
}
