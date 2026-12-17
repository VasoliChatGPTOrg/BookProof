using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite
{
    // #138, #656. Preserve the incremental comparison checks from CoreSuite.SourceTransforms through the review API.
    [ Fact( DisplayName = "Incremental comparison reuses stable outer regions and retains a changed original anchor" ) ]
    public async Task IncrementalComparison()
    {
        var body = string.Join( "",
            Enumerable.Range( 0, 120 ).Select( i => $"<p id='p{i}'>Paragraph {i} alpha{i} beta{i} gamma{i} delta{i} epsilon{i} zeta{i} eta{i} theta{i} final{i}.</p>" ) );
        var before = await Html( body, name: "original.html" );
        var text = body.Replace( "gamma20", "changed20" ).Replace( "gamma80", "changed80" );
        var after = await Html( text, name: "revision.html" );
        var previous = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var selected = previous.Changes.Last();
        var selection = new ComparisonSelection( previous, selected, before );
        var project = new ReviewProject
        {
            Before = before,
            After = after,
            Options = previous.Options
        };
        var revised = await Html( text.Replace( "gamma50", "changed50" ), name: "revision.html" );
        var updated = ComparisonEngine.Update( previous, before, revised, new(), ct: TestContext.Current.CancellationToken );
        var full = ComparisonEngine.Compare( before, revised, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( updated.Changes.SequenceEqual( full.Changes ) );
        Assert.True( updated.RecomputedTokens < full.RecomputedTokens / 2 );
        Assert.True( selection.Restore( project, updated ).Change?.Fingerprint == selected.Fingerprint );
        var edited = await Html( text.Replace( "changed80", "revised80" ), name: "revision.html" );
        var next = ComparisonEngine.Update( previous, before, edited, new(), ct: TestContext.Current.CancellationToken );
        var retained = selection.Restore( project, next ).Change;
        Assert.True( retained is not null && retained.BeforeStart == selected.BeforeStart && retained.Fingerprint != selected.Fingerprint );
        var resolved = await Html( text.Replace( "changed80", "gamma80" ), name: "revision.html" );
        var cleared = ComparisonEngine.Update( previous, before, resolved, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( selection.Restore( project, cleared ) is ( null, true ) );
        for ( var round = 0; round < 12; round ++ )
        {
            var current = await Html( body.Replace( $"gamma{10 + round * 8}", $"updated{round} čćž" ), name: "revision.html" );
            var actual = ComparisonEngine.Update( previous, before, current, new(), ct: TestContext.Current.CancellationToken );
            var expected = ComparisonEngine.Compare( before, current, new(), ct: TestContext.Current.CancellationToken );
            Assert.True( actual.Changes.SequenceEqual( expected.Changes ), "Incremental result differs from a fresh comparison." );
            previous = actual;
        }
    }
}
