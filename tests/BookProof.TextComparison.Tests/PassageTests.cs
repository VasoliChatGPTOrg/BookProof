using System.Text;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Projection;
using Xunit;

namespace Vipl.BookProof.TextComparison.Tests;

/// <summary>
/// Issue #737 (WIN19-012, "Align corresponding passages"): "Compare 55 passages against 56 with one insertion, repeated headings and one
/// deletion plus replacement. Highlight both ranges, represent gaps and avoid pairing unrelated passages. Test a document with no reliable
/// matches." These tests hold what every view of a comparison takes from it: which passages belong together and what the differences are.
/// </summary>
public sealed class PassageTests
{
    private const string Inserted = "A wholly new passage was put here by the editor of the second edition, and the reader of the book is the one to decide about it.";

    private const string Replacement = "In the evening the captain wrote a letter to the owner of the ship, and the answer was that half of the cargo belonged to the crew.";

    private static readonly string[] Subjects = [ "harbor", "winter", "library", "orchard", "railway", "market", "theater", "mountain", "garden", "hospital", "kitchen" ];

    // #737. The passages share many small words. Before this issue the replaced passage was shown as twelve small differences, each of them
    // between words of two passages that have nothing to do with each other.
    [ Fact( DisplayName = "An inserted and a replaced passage are one difference each among 55 passages with repeated headings" ) ]
    public async Task InsertionAndReplacement()
    {
        const int insertedAfter = 14, replaced = 33;
        List<string> before = [], after = [];
        for ( var index = 0; index < 50; index ++ )
        {
            if ( index % 10 == 0 )
            {
                before.Add( "<h2>Notes</h2>" );
                after.Add( "<h2>Notes</h2>" );
            }

            before.Add( $"<p>{Passage( index )}</p>" );
            after.Add( $"<p>{( index == replaced ? Replacement : Passage( index ) )}</p>" );
            if ( index == insertedAfter )
            {
                after.Add( $"<p>{Inserted}</p>" );
            }
        }

        Assert.Equal( ( 55, 56 ), ( before.Count, after.Count ) );
        var comparison = await Compare( before, after );
        Assert.Equal( [ ( "", Inserted ), ( Passage( replaced ), Replacement ) ], comparison.Changes.Select( change => ( change.BeforeText, change.AfterText ) ) );
        Assert.Equal( [ ChangeKind.Added, ChangeKind.Changed ], comparison.Changes.Select( change => change.Category ) );

        // Both ranges are whole passages, and every other passage and every heading has its own counterpart.
        var pairs = Pairs( comparison );
        var inserted = after.IndexOf( $"<p>{Inserted}</p>" );
        var gap = before.IndexOf( $"<p>{Passage( replaced )}</p>" );
        Assert.Equal( Enumerable.Range( 0, before.Count ).Where( index => index != gap ).Select( index => ( index, index < inserted ? index : index + 1 ) ), pairs );
    }

    // #737. "Test a document with no reliable matches": the "the" and "of" of two texts about different things are no match.
    [ Theory( DisplayName = "Two texts about different things have no matches and are one difference" ) ]
    [ InlineData( DiffGranularity.Word ) ]
    [ InlineData( DiffGranularity.Character ) ]
    public async Task NoReliableMatches( DiffGranularity granularity )
    {
        string[] before =
        [
            "<p>The harbor of the town was the place where the ships of the company kept the coal and the salt of the winter.</p>",
            "<p>It was said that the master of the harbor knew the name of every captain, and the captain knew the name of the master.</p>"
        ];
        string[] after =
        [
            "<p>In the second chapter the author describes the method of the experiment and the reasons for the choice of the material.</p>",
            "<p>The results of the measurement are in the table, and the error of the method is the subject of the last part of the paper.</p>"
        ];
        var comparison = await Compare( before, after, granularity );
        Assert.Empty( comparison.Matches );
        var change = Assert.Single( comparison.Changes );
        Assert.Equal( ( comparison.Before.Text.TrimEnd(), comparison.After.Text.TrimEnd() ), ( change.BeforeText, change.AfterText ) );
    }

    // #737, "repeated headings". The new section can be cut out as its own heading and text, or as its text and the heading that follows.
    // Both leave the same words, and only the first is the section that was inserted.
    [ Fact( DisplayName = "A section inserted under a repeated heading is its heading with its text" ) ]
    public async Task SectionUnderRepeatedHeading()
    {
        string[] before = [ "<h2>Notes</h2>", $"<p>{Passage( 1 )}</p>", "<h2>Notes</h2>", $"<p>{Passage( 2 )}</p>" ];
        string[] after = [ .. before[ .. 2 ], "<h2>Notes</h2>", $"<p>{Inserted}</p>", .. before[ 2 .. ] ];
        var comparison = await Compare( before, after );
        Assert.Equal( "Notes\n" + Inserted, Assert.Single( comparison.Changes ).AfterText );
        Assert.Equal( [ ( 0, 0 ), ( 1, 1 ), ( 2, 4 ), ( 3, 5 ) ], Pairs( comparison ) );
    }

    // #737, "repeated headings". A heading is one word. The many small words of the replaced passages around it must not outweigh it.
    [ Fact( DisplayName = "A heading between two replaced passages keeps its counterpart" ) ]
    public async Task HeadingBetweenReplacedPassages()
    {
        string[] before = [ $"<p>{Passage( 1 )}</p>", $"<p>{Passage( 2 )}</p>", "<h2>Notes</h2>", $"<p>{Passage( 3 )}</p>", $"<p>{Passage( 4 )}</p>" ];
        string[] after = [ before[ 0 ], $"<p>{Inserted}</p>", before[ 2 ], $"<p>{Replacement}</p>", before[ 4 ] ];
        var comparison = await Compare( before, after );
        Assert.Equal( [ ( 0, 0 ), ( 2, 2 ), ( 4, 4 ) ], Pairs( comparison ) );
        Assert.Equal( [ ( Passage( 2 ), Inserted ), ( Passage( 3 ), Replacement ) ], comparison.Changes.Select( change => ( change.BeforeText, change.AfterText ) ) );
    }

    // #737 must not make corrections coarser: a passage that is the same passage after heavy correction still shows each corrected word, as
    // do a heading and a short line, which have too few words to tell. The rows are the corrected words of each text.
    [ Theory( DisplayName = "A corrected passage keeps its differences word by word" ) ]
    [ InlineData( "<p>The old harbor was closed in winter, and every ship stayed there.</p>", "<p>The new harbor was opened in summer, and every boat stayed here.</p>", 5 ) ]
    [ InlineData( "<h2>Chapter 1</h2>", "<h2>Chapter 2</h2>", 1 ) ]
    [ InlineData( "<p>Yes, he said.</p>", "<p>No, he said.</p>", 1 ) ]
    public async Task CorrectedPassage( string before, string after, int corrected )
    {
        var comparison = await Compare( [ before ], [ after ] );
        Assert.Equal( corrected, comparison.Changes.Count );
        Assert.All( comparison.Changes, change => Assert.DoesNotContain( ' ', change.BeforeText ) );
    }

    // #737 with #739 ("Update matches, counts and linked positions"): an edit elsewhere in the book compares only its surroundings again, and
    // a replaced passage must come out of that as it does out of a full comparison.
    [ Fact( DisplayName = "A replaced passage is the same difference after an edit elsewhere" ) ]
    public async Task ReplacementAfterEdit()
    {
        string[] before = [ .. Enumerable.Range( 0, 30 ).Select( index => $"<p>{Passage( index )}</p>" ) ];
        string[] after = [ .. before ];
        after[ 8 ] = $"<p>{Replacement}</p>";
        var token = TestContext.Current.CancellationToken;
        var options = new CompareOptions( Scope: TextScope.All );
        var previous = await Compare( before, after );
        after[ 21 ] = $"<p>{Inserted}</p>";
        Book original = await Load( before ), revision = await Load( after );
        var updated = ComparisonEngine.Update( previous, original, revision, options, token );
        var full = ComparisonEngine.Compare( original, revision, options, token );
        Assert.True( updated.RecomputedTokens < full.RecomputedTokens / 2, $"{updated.RecomputedTokens} of {full.RecomputedTokens} words were compared again" );
        Assert.Equal( full.Changes, updated.Changes );
        Assert.Equal( [ Replacement, Inserted ], updated.Changes.Select( change => change.AfterText ) );
    }

    private static string Passage( int index ) => $"The {Subjects[ index % 11 ]} of the year {1800 + index} was the place where the people of the town kept the record of the " +
        $"{Subjects[ ( index * 7 + 3 ) % 11 ]}, and it was said that number {index} of the books was the best of them.";

    /// <summary>The passages with matched words, as pairs of their places in both texts.</summary>
    private static IEnumerable<( int Before, int After )> Pairs( Comparison comparison ) => comparison.Matches
        .SelectMany( run => Enumerable.Range( 0, run.Count ).Select( offset => ( PassageOf( comparison.Before, run.BeforeIndex + offset ), PassageOf( comparison.After, run.AfterIndex + offset ) ) ) )
        .Distinct();

    private static int PassageOf( TextProjection text, int token ) => text.BlockAt( text.Tokens[ token ].Start )!.Index;

    private static async Task<Comparison> Compare( IEnumerable<string> before, IEnumerable<string> after, DiffGranularity granularity = DiffGranularity.Word )
    {
        var options = new CompareOptions( Scope: TextScope.All, Granularity: granularity );
        return ComparisonEngine.Compare( await Load( before ), await Load( after ), options, TestContext.Current.CancellationToken );
    }

    private static Task<Book> Load( IEnumerable<string> passages ) =>
        Book.LoadBytesAsync( "text.html", Encoding.UTF8.GetBytes( "<body>" + string.Concat( passages ) + "</body>" ), ct: TestContext.Current.CancellationToken );
}
