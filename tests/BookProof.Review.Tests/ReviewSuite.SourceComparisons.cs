using Vipl.BookProof.ReviewEngine;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

// #650 and #667. Preserve the original CoreSuite.SourceComparisons cases and assertions with their owner.
public sealed partial class ReviewSuite
{
    [ Fact( DisplayName = "Source comparison lists only changed XHTML and CSS files, pairs documents by path and reading order, and numbers each side's lines" ) ]
    public async Task ListsChangedXhtml()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body>\n<p>One</p>\n<p>Two</p>\n<p>Three</p>\n</body></html>";
        var before = await ContentsBook( ContentsNavigation );
        var after = await ContentsBook( ContentsNavigation );
        await before.ReplaceDocumentSourceAsync( "b.xhtml", chapter, ct: TestContext.Current.CancellationToken );
        await after.ReplaceDocumentSourceAsync( "b.xhtml", chapter.Replace( "<p>Two</p>", "<p>Two!</p>\n<p>Extra</p>", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        after.Resources[ "style.css" ] = [ .. "p { margin: 0 }"u8 ];
        var files = BookSourceComparison.Compare( before, after, ct: TestContext.Current.CancellationToken );
        CheckComparedFiles( files, [ ( "b.xhtml", "b.xhtml" ), ( null, "style.css" ) ], "Only the changed chapter and the added stylesheet should be listed: " );
        Assert.True( files[ 0 ].Lines.Select( line => ( line.Kind, line.BeforeLine, line.AfterLine ) ).SequenceEqual( new ( SourceLineKind, int?, int? )[]
        {
            ( SourceLineKind.Same, 1, 1 ),
            ( SourceLineKind.Same, 2, 2 ),
            ( SourceLineKind.Removed, 3, null ),
            ( SourceLineKind.Added, null, 3 ),
            ( SourceLineKind.Added, null, 4 ),
            ( SourceLineKind.Same, 4, 5 ),
            ( SourceLineKind.Same, 5, 6 )
        } )
            && files[ 0 ].Changes.SequenceEqual( new[] { 2 } )
            && files[ 1 ].Lines.Single() is { Kind: SourceLineKind.Added, AfterLine: 1 },
            "The lines were not aligned and numbered on each side" );
        var original = BookSourceComparison.Compare( await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ), await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( original.Length > 0
            && original[ 0 ] is { BeforePath: "original.html", AfterPath: "book.xhtml" }
            && original.All( file => file.Lines.Where( line => line.BeforeLine is not null ).Select( line => line.BeforeLine!.Value ).SequenceEqual( Enumerable.Range( 1, file.Lines.Count( line => line.BeforeLine is not null ) ) ) ),
            "Documents with different names were not paired by reading order with consecutive line numbers" );
    }

    // Issue #500 (TD-53): a file comparison keeps its lines and change positions in immutable arrays, whose own equality
    // compares array identity. The comparison compares and hashes them by content, so comparing the same books again gives
    // equal results, and one changed line makes a comparison differ.
    [ Fact( DisplayName = "Comparing the same sources again gives equal file comparisons, and a changed line makes them differ" ) ]
    public async Task ComparesSourcesDeterministically()
    {
        var before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
        var after = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var first = BookSourceComparison.Compare( before, after, ct: TestContext.Current.CancellationToken );
        var second = BookSourceComparison.Compare( before, after, ct: TestContext.Current.CancellationToken );
        Assert.True( first.Length > 0
            && first.SequenceEqual( second )
            && first.Select( comparison => comparison.GetHashCode() ).SequenceEqual( second.Select( comparison => comparison.GetHashCode() ) ),
            "Comparing the same sources twice gave different results" );
        var file = first[ 0 ];
        var changedLine = file.Lines[ ^ 1 ] with
        {
            Text = file.Lines[ ^ 1 ].Text + "!"
        };
        var edited = new SourceFileComparison( file.BeforePath, file.AfterPath, [ .. file.Lines.SkipLast( 1 ), changedLine ] );
        Assert.True( file != edited, "A changed line left the comparison equal" );
    }

    // Shared by the source comparison and split comparison tests: one owner for checking which files a source comparison
    // lists as before/after pairs, with the listed paths appended to the test's own failure message. Same gate and owner
    // request as above.
    private static void CheckComparedFiles( IReadOnlyList<SourceFileComparison> files, ( string? Before, string? After )[] expected, string message ) => Assert.True( files.Select( file => ( file.BeforePath, file.AfterPath ) ).SequenceEqual( expected ),
        message + string.Join( ", ", files.Select( file => file.Path ) ) );
}
