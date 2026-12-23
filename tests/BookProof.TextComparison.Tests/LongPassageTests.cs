using System.Collections;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Projection;
using Xunit;

namespace Vipl.BookProof.TextComparison.Tests;

/// <summary>Comparisons of long passages that have no word to hold on to, because each of their words occurs many times.</summary>
public sealed class LongPassageTests
{
    private const int CommonWords = 50;

    // Issue #63 (QUALITY-09, "representative large local documents"), found with a real book of 840,000 words beside a short
    // original: the anchored comparison of #209 and #215 diffs a region without anchors exactly, whatever its size, and the
    // time of that grows with the square of the words that differ, so the comparison did not end. Such a passage has no
    // alignment worth the time. It is one change, at either granularity, and not a scatter of matched common words.
    [ Theory( DisplayName = "A long text beside another one with only common words in common is one change" ) ]
    [ InlineData( 12, 60_000, DiffGranularity.Word ) ]
    [ InlineData( 12, 60_000, DiffGranularity.Character ) ]
    [ InlineData( 60_000, 12, DiffGranularity.Word ) ]
    [ InlineData( 30_000, 30_000, DiffGranularity.Word ) ]
    public async Task UnrelatedLongText( int before, int after, DiffGranularity granularity )
    {
        // The two passages have no word in common at their ends, so all of one gives way to all of the other.
        string original = Passage( [ "first", .. Words( before - 2, 1 ), "last" ] ), revision = Passage( [ "one", .. Words( after - 2, 2 ), "two" ] );
        var change = Assert.Single( await Changes( "<p>Before.</p>" + original + "<p>After.</p>", "<p>Before.</p>" + revision + "<p>After.</p>", granularity ) );
        Assert.Equal( ( before, after ), ( WordCount( change.BeforeText ), WordCount( change.AfterText ) ) );
    }

    // Issues #209 and #215 ("small books keep their exact diff", 6a372e7c8), kept by the limit of #63: what decides is how much
    // differs, not how long the text is. A long text without a unique word still names every edited word on its own. Its words
    // follow each other in a circle, so an edited word has only one shortest comparison with the word that stood there.
    [ Fact( DisplayName = "A long text without unique words still compares exactly when little of it differs" ) ]
    public async Task FewDifferences()
    {
        const int interval = 5000;
        string[] words = [ .. Enumerable.Range( 0, 60_000 ).Select( index => "word" + index % CommonWords ) ];
        string[] edited = [ .. words.Select( ( word, index ) => index % interval == interval / 2 ? "edited" : word ) ];
        var changes = await Changes( Passage( words ), Passage( edited ), DiffGranularity.Word );
        Assert.Equal( words.Where( ( _, index ) => index % interval == interval / 2 ), changes.Select( change => change.BeforeText.Trim() ) );
        Assert.All( changes, change => Assert.Equal( "edited", change.AfterText.Trim() ) );
    }

    // Issue #63: Cancel ended the wait but not the work, which kept a processor busy until its end. The words cancel the
    // comparison themselves, after a number of reads that falls into the search for the differences, so no clock takes part.
    [ Fact( DisplayName = "A canceled comparison of long texts stops in the middle of its search" ) ]
    public void CancelStopsSearch()
    {
        const int words = 30_000, canceledAt = words + 10_000;
        using var cancellation = new CancellationTokenSource();
        var before = new CancelingWords( Words( words, 1 ), canceledAt, cancellation );
        Assert.Throws<OperationCanceledException>( () => ComparisonEngine.MatchedKeys( before, Words( words, 2 ), cancellation.Token ) );
        Assert.InRange( before.Reads, canceledAt, canceledAt + 1000 );
    }

    private static async Task<IReadOnlyList<TextChange>> Changes( string original, string revision, DiffGranularity granularity )
    {
        var token = TestContext.Current.CancellationToken;
        var before = await Book.LoadBytesAsync( "before.html", System.Text.Encoding.UTF8.GetBytes( original ), ct: token );
        var after = await Book.LoadBytesAsync( "after.html", System.Text.Encoding.UTF8.GetBytes( revision ), ct: token );
        var options = new CompareOptions
        {
            Granularity = granularity
        };
        return ComparisonEngine.Compare( before, after, options, token ).Changes;
    }

    /// <summary>Words that each occur many times, in an order the seed decides.</summary>
    private static string[] Words( int count, int seed )
    {
        var random = new Random( seed );
        return [ .. Enumerable.Range( 0, count ).Select( _ => "word" + random.Next( CommonWords ) ) ];
    }

    private static string Passage( IEnumerable<string> words ) => string.Concat( words.Chunk( 100 ).Select( paragraph => "<p>" + string.Join( ' ', paragraph ) + "</p>" ) );

    private static int WordCount( string text ) => text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ).Length;

    /// <summary>Words that cancel the comparison when they are read for the given time.</summary>
    private sealed class CancelingWords( string[] words, int canceledAt, CancellationTokenSource cancellation ) : IReadOnlyList<string>
    {
        internal int Reads { get; private set; }

        public int Count => words.Length;

        public string this[ int index ]
        {
            get
            {
                if ( ++ Reads == canceledAt )
                {
                    cancellation.Cancel();
                }

                return words[ index ];
            }
        }

        public IEnumerator<string> GetEnumerator() => ( ( IEnumerable<string> ) words ).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
