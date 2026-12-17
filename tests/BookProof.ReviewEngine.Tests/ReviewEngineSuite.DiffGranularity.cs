using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    private static readonly CompareOptions CharacterGranularity = new( Granularity: DiffGranularity.Character );

    [ Fact( DisplayName = "Character granularity reports grapheme runs inside repeated words and keeps changes that read the same at both granularities stable" ) ]
    public async Task CharacterLevelChanges()
    {
        const string decomposed = "naïve";
        var ( before, after ) = await ChapterPair( $"<p>cat cat and {decomposed} and colour end</p>", "<p>cat cut and naive and color end added</p>" );
        var words = ComparisonEngine.Compare( before, after, new(), ct: TestContext.Current.CancellationToken );
        var characters = ComparisonEngine.Compare( before, after, CharacterGranularity, ct: TestContext.Current.CancellationToken );
        Assert.True( words.Changes.Select( change => change.BeforeText ).SequenceEqual( [ "cat", decomposed, "colour", "" ] ),
            "Word granularity did not report whole words: " + string.Join( " | ", words.Changes.Select( change => change.BeforeText + "→" + change.AfterText ) ) );
        Assert.True( characters.Changes.Select( change => ( change.BeforeText, change.AfterText ) ).SequenceEqual( [ ( "a", "u" ), ( "ï", "i" ), ( "u", "" ), ( "", "added" ) ] ),
            "Character granularity split a grapheme or reported whole words: " + string.Join( " | ", characters.Changes.Select( change => change.BeforeText + "→" + change.AfterText ) ) );
        var repeated = characters.Changes[ 0 ];
        Assert.True( characters.Before.Text.Substring( repeated.BeforeStart - 1, 3 ) == "cat"
            && repeated.BeforeStart == characters.Before.Text.IndexOf( "cat", characters.Before.Text.IndexOf( "cat", StringComparison.Ordinal ) + 1, StringComparison.Ordinal ) + 1,
            "The repeated word change did not stay in its own occurrence" );
        Assert.True( words.Changes[ ^ 1 ].Fingerprint == characters.Changes[ ^ 1 ].Fingerprint
            && words.Changes[ 0 ].Fingerprint != repeated.Fingerprint, "Only changes that read the same at both granularities may share a review identity" );
    }

    [ Fact( DisplayName = "Restore Original at character granularity edits inside the word without adding word boundaries" ) ]
    public async Task RestoreOriginalGranularity()
    {
        var ( before, after ) = await ChapterPair( "<p>cat colour end</p>", "<p>cut color end</p>" );
        var session = ReviewSession( before, after, CharacterGranularity );
        foreach ( var _ in Enumerable.Range( 0, 2 ) )
        {
            var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options, ct: TestContext.Current.CancellationToken );
            await session.ReviewChangeAsync( comparison, comparison.Changes[ 0 ], ChangeReviewAction.RestoreOriginal, ct: TestContext.Current.CancellationToken );
        }

        Assert.True( TextProjection.Build( session.Project.After!, session.Project.Options, cancellationToken: TestContext.Current.CancellationToken ).Text == TextProjection.Build( before, session.Project.Options, cancellationToken: TestContext.Current.CancellationToken ).Text,
            "Restoring grapheme changes did not reproduce the original words" );
    }
}
