namespace Vipl.BookProof.App.Tests;

/// <summary>
/// One of several parallel parts of the GUI suite, read from <c>BOOKPROOF_TEST_SHARD</c> as <c>index/count</c> (1-based).
/// </summary>
/// <remarks>
/// Issue #676 (measured reduction of the edit-to-feedback loop without weaker verification): CI runs the suite in
/// parallel jobs. A shard owns every top-level check whose position in the suite's fixed order leaves remainder
/// <c>index - 1</c> after division by <c>count</c>, so the shards of one count partition the suite exactly: every check
/// runs in one shard and none in two. Without the variable the single shard owns every check.
/// </remarks>
internal readonly record struct GuiShard( int Index, int Count )
{
    internal const string Variable = "BOOKPROOF_TEST_SHARD";

    internal static GuiShard Whole { get; } = new( 1, 1 );

    internal static GuiShard FromEnvironment() => Parse( Environment.GetEnvironmentVariable( Variable ) );

    internal static GuiShard Parse( string? text )
    {
        if ( string.IsNullOrWhiteSpace( text ) )
            return Whole;
        var parts = text.Split( '/' );
        if ( parts is [ var index, var count ] && int.TryParse( index, out var number ) && int.TryParse( count, out var total ) && total >= 1 && number >= 1 && number <= total )
            return new( number, total );
        throw new ArgumentException( $"{Variable} must be index/count with 1 <= index <= count, not '{text}'." );
    }

    /// <summary>Whether this shard runs the top-level check at the given zero-based position.</summary>
    internal bool Owns( int position ) => position % Count == Index - 1;

    /// <summary>The suffix of the suite's result line that names this shard, empty for the whole suite.</summary>
    internal string Summary( int topLevelChecks ) => Count == 1 ? "" : $" Shard {Index}/{Count} of {topLevelChecks} top-level checks.";
}
