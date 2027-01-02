using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    private const string LostPassages = "<p>The harbor of the town was the place where the ships of the company kept the coal and the salt.</p>" +
        "<p>It was said that the master of the harbor knew the name of every captain.</p>";
    private const string OtherPassages = "<p>In the second chapter the author describes the method of the experiment and the reasons for it.</p>" +
        "<p>The results of the measurement are in the table, and the error of the method is small.</p>";

    // Issue #737: a passage that was replaced by another one is one difference. Issue #34 restores a difference to its own place, and that holds
    // for the whole passage too: one decision brings back what earlier versions asked about word by word.
    [ Theory( DisplayName = "A replaced passage is restored whole with one decision" ) ]
    [ InlineData( 1 ) ]
    [ InlineData( 2 ) ]
    public async Task RestoresReplacedPassage( int passages )
    {
        string lost = First( LostPassages ), other = First( OtherPassages );
        var ( before, after ) = await ChapterPair( "<p>Before.</p>" + lost + "<p>After.</p>", "<p>Before.</p>" + other + "<p>After.</p>" );
        var ( session, comparison ) = ComparedSession( before, after );
        var replaced = Assert.Single( comparison.Changes );
        await session.ReviewChangeAsync( comparison, replaced, ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
        var restored = ComparisonEngine.Compare( before, session.Project.After!, new(), ct: TestContext.Current.CancellationToken );
        Assert.Empty( restored.Changes );
        Assert.Equal( restored.Before.Blocks.Select( block => block.Length ), restored.After.Blocks.Select( block => block.Length ) );
        return;

        string First( string text ) => passages == 1 ? text[ .. ( text.IndexOf( "</p>", StringComparison.Ordinal ) + "</p>".Length ) ] : text;
    }

    // Issue #37 (REVIEW-10) keeps decisions with unchanged content. A project of an earlier version names the small differences that #737 joined.
    // Who confirmed all of them confirmed the passage, and who left one open did not.
    [ Theory( DisplayName = "Decisions about all parts of a replaced passage become a decision about the passage" ) ]
    [ InlineData( 0, true ) ]
    [ InlineData( 1, false ) ]
    public async Task ReplacedPassageKeepsDecisions( int open, bool decided )
    {
        var ( before, after ) = await ChapterPair( LostPassages, OtherPassages );
        var ( session, comparison ) = ComparedSession( before, after );
        var replaced = Assert.Single( comparison.Changes );
        var parts = comparison.FormerParts[ replaced.Fingerprint ];
        Assert.True( parts.Count > 10, $"The earlier version showed {parts.Count} parts" );
        session.ReplaceReviewDecisions( [ .. parts.Skip( open ).Select( part => part.Fingerprint ) ] );
        Assert.True( session.RetainReviewed( comparison, BookRevision.Capture( before ), BookRevision.Capture( after ) ) );
        Assert.Equal( decided ? [ replaced.Fingerprint ] : [], session.Project.Reviewed );
    }

    /// <summary>A review of two books and their comparison with the default options.</summary>
    private static ( EditingSession Session, Comparison Comparison ) ComparedSession( Book before, Book after ) =>
        ( ReviewSession( before, after, new() ), ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken ) );
}
