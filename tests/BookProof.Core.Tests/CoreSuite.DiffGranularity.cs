namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static readonly CompareOptions CharacterGranularity = new( Granularity: DiffGranularity.Character );

    /// <summary>Original and revision one-chapter books with the given bodies.</summary>
    private static async Task<( Book Before, Book After )> ChapterPair( string before, string after )
        => ( await ChapterBook( ( "chapter.xhtml", before ) ), await ChapterBook( ( "chapter.xhtml", after ) ) );

    /// <summary>The chapter pair and its comparison with default options.</summary>
    private static async Task<( Book Before, Book After, Comparison Comparison )> ComparedChapters( string before, string after )
    {
        var ( original, revision ) = await ChapterPair( before, after );
        return ( original, revision, ComparisonEngine.Compare( original, revision, new() ) );
    }

    private async Task DiffGranularityChecks()
    {
        await Test( "Character granularity reports grapheme runs inside repeated words and keeps changes that read the same at both granularities stable",
            async () =>
            {
                const string decomposed = "naïve";
                var ( before, after ) = await ChapterPair( $"<p>cat cat and {decomposed} and colour end</p>", "<p>cat cut and naive and color end added</p>" );
                var words = ComparisonEngine.Compare( before, after, new() );
                var characters = ComparisonEngine.Compare( before, after, CharacterGranularity );
                Check( words.Changes.Select( change => change.BeforeText ).SequenceEqual( [ "cat", decomposed, "colour", "" ] ),
                    "Word granularity did not report whole words: " + string.Join( " | ", words.Changes.Select( change => change.BeforeText + "→" + change.AfterText ) ) );
                Check( characters.Changes.Select( change => ( change.BeforeText, change.AfterText ) ).SequenceEqual( [ ( "a", "u" ), ( "ï", "i" ), ( "u", "" ), ( "", "added" ) ] ),
                    "Character granularity split a grapheme or reported whole words: " + string.Join( " | ", characters.Changes.Select( change => change.BeforeText + "→" + change.AfterText ) ) );
                var repeated = characters.Changes[ 0 ];
                Check( characters.Before.Text.Substring( repeated.BeforeStart - 1, 3 ) == "cat" && repeated.BeforeStart == characters.Before.Text.IndexOf( "cat", characters.Before.Text.IndexOf( "cat", StringComparison.Ordinal ) + 1, StringComparison.Ordinal ) + 1,
                    "The repeated word change did not stay in its own occurrence" );
                Check( words.Changes[ ^ 1 ].Fingerprint == characters.Changes[ ^ 1 ].Fingerprint && words.Changes[ 0 ].Fingerprint != repeated.Fingerprint,
                    "Only changes that read the same at both granularities may share a review identity" );
            } );

        await Test( "Restore Original at character granularity edits inside the word without adding word boundaries",
            async () =>
            {
                var ( before, after ) = await ChapterPair( "<p>cat colour end</p>", "<p>cut color end</p>" );
                var session = ReviewSession( before, after, CharacterGranularity );
                foreach ( var _ in Enumerable.Range( 0, 2 ) )
                {
                    var comparison = ComparisonEngine.Compare( session.Project.Before!, session.Project.After!, session.Project.Options );
                    await session.ReviewChangeAsync( comparison, comparison.Changes[ 0 ], ChangeReviewAction.RestoreOriginal );
                }

                Check( TextProjection.Build( session.Project.After!, session.Project.Options ).Text == TextProjection.Build( before, session.Project.Options ).Text,
                    "Restoring grapheme changes did not reproduce the original words" );
            } );
    }
}
