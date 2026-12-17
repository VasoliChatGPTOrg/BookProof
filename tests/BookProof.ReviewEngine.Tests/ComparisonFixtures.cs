using Vipl.BookProof.Projection;
using Vipl.BookProof.Core;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.TestFixtures;

// #656. Shared only by suites that exercise comparison and review commands.
public abstract class ComparisonFixtures : BookFixtureSuite
{
    public static Comparison Compare( Book a, Book b, TextScope scope = TextScope.MainText ) => ComparisonEngine.Compare( a, b, new CompareOptions( Scope: scope ) );

    /// <summary>The chapter pair and its comparison with default options.</summary>
    public static async Task<( Book Before, Book After, Comparison Comparison )> ComparedChapters( string before, string after )
    {
        var ( original, revision ) = await ChapterPair( before, after );
        return ( original, revision, ComparisonEngine.Compare( original, revision, new() ) );
    }

    // #656 and #667. Start corrections and draft application with every occurrence reviewed.
    public static async Task<( EditingSession Session, Comparison Comparison )> ReviewedFixtureAsync()
    {
        var ( session, comparison ) = await BatchFixture();
        foreach ( var change in comparison.Changes )
        {
            session.MarkReviewed( change, true );
        }

        return ( session, comparison );
    }

    // #656. Both Apply and resource moves should retain decisions from the untouched chapter.
    public static async Task<( EditingSession Session, Comparison Comparison, SourceBuffer Draft, string[] Retained )> ReviewedDraftAsync( string replacement )
    {
        var ( session, comparison ) = await ReviewedFixtureAsync();
        var retained = comparison.Changes.Where( change => comparison.FileOf( change )?.Path == "b.xhtml" ).Select( change => change.Fingerprint ).ToArray();
        var buffer = session.Open( BookSide.Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "new", replacement, StringComparison.Ordinal ) );
        return ( session, comparison, buffer, retained );
    }

    public static async Task<( EditingSession Session, Comparison Comparison )> BatchFixture( long historyBytes = EditingSession.DefaultHistoryByteLimit )
    {
        // #643. Match the host when a fixture applies review decisions across changes.
        ReviewEdits.Register();
        var before = await ChapterBook( ( "a.xhtml", "<p>First old ending. Another old ending.</p>" ), ( "b.xhtml", "<p>Third old ending. Fourth old ending.</p>" ) );
        var after = await ChapterBook( ( "a.xhtml", "<p>First new ending. Another new ending.</p>" ), ( "b.xhtml", "<p>Third new ending. Fourth new ending.</p>" ) );
        var session = new EditingSession( new ReviewProject
        {
            Before = before,
            After = after
        }, historyByteLimit: historyBytes );
        var comparison = ComparisonEngine.Compare( before, after, session.Project.Options );
        return ( session, comparison );
    }
}
