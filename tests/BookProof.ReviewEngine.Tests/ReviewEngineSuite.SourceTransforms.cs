using Xunit;
using CompareOptions = Vipl.BookProof.Projection.CompareOptions;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{

    // Issue #138 (DIFF-13): after revision edits only the necessary diff regions are recomputed; repeated anchors fall
    // back to a full comparison, and changed options invalidate the incremental state.
    [ Fact( DisplayName = "Incremental comparison falls back for repeated anchors and invalidates changed options" ) ]
    public async Task IncrementalComparisonChanges()
    {
        var repeated = Enumerable.Repeat( "<p>The same repeated sentence has many common words and no unique textual anchor at all.</p>", 100 ).ToArray();
        var before = await Html( string.Concat( repeated ) );
        var old = ComparisonEngine.Compare( before, before, new(), ct: TestContext.Current.CancellationToken );
        repeated[ 50 ] = "<p>A changed sentence with punctuation!</p>";
        var after = await Html( string.Concat( repeated ) );
        var updated = ComparisonEngine.Update( old, before, after, new(), ct: TestContext.Current.CancellationToken );
        var full = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( updated.Changes.SequenceEqual( full.Changes ) && updated.RecomputedTokens == full.RecomputedTokens );
        var options = new CompareOptions( IgnoreWhitespace: false );
        var changed = ComparisonEngine.Update( updated, before, after, options, ct: TestContext.Current.CancellationToken );
        Assert.True( changed.Changes.SequenceEqual( ComparisonEngine.Compare( before, after, options, ct: TestContext.Current.CancellationToken ).Changes ) );
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        try
        {
            ComparisonEngine.Update( old, before, after, new(), cancel.Token );
            throw new CheckFailedException( "Ignored cancellation" );
        }
        catch ( OperationCanceledException )
        {
        }
    }
}
