using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Review;

/// <summary>
/// Compares the XHTML documents and CSS stylesheets of two books by their source lines, separately from the semantic
/// text comparison. Files pair by path, and documents that no path pairs follow their spine order, so a renamed or
/// split chapter still has a counterpart. Only files whose sources differ are listed.
/// </summary>
public static class BookSourceComparison
{
    public static ImmutableArray<SourceFileComparison> Compare( Book? before, Book? after, CancellationToken ct = default )
    {
        var files = new List<SourceFileComparison>();
        foreach ( var ( beforePath, afterPath ) in Pairs( before, after ) )
        {
            ct.ThrowIfCancellationRequested();
            var beforeSource = beforePath is null ? "" : before!.GetResourceSource( beforePath );
            var afterSource = afterPath is null ? "" : after!.GetResourceSource( afterPath );
            if ( beforePath is not null && afterPath is not null && beforeSource == afterSource )
                continue;
            files.Add( SourceComparison.CompareSource( beforePath, beforeSource, afterPath, afterSource, ct ) );
        }

        return [ .. files ];
    }

    /// <summary>Pairs files with the same path, then the remaining documents in spine order, then lists the rest alone.</summary>
    private static IEnumerable<( string? Before, string? After )> Pairs( Book? before, Book? after )
    {
        var beforeFiles = Sources( before );
        var afterFiles = Sources( after );
        var matched = afterFiles.Where( path => beforeFiles.Contains( path ) ).ToArray();
        foreach ( var path in matched )
        {
            yield return ( path, path );
        }

        var beforeDocuments = before?.Documents.Select( document => document.Path ).Where( path => !matched.Contains( path ) ).ToArray() ?? [];
        var afterDocuments = after?.Documents.Select( document => document.Path ).Where( path => !matched.Contains( path ) ).ToArray() ?? [];
        var paired = Math.Min( beforeDocuments.Length, afterDocuments.Length );
        for ( var index = 0; index < paired; index ++ )
        {
            yield return ( beforeDocuments[ index ], afterDocuments[ index ] );
        }

        var used = matched.Concat( beforeDocuments.Take( paired ) ).Concat( afterDocuments.Take( paired ) ).ToHashSet( StringComparer.Ordinal );
        foreach ( var path in beforeFiles.Where( path => !used.Contains( path ) && !afterFiles.Contains( path ) ) )
        {
            yield return ( path, null );
        }

        foreach ( var path in afterFiles.Where( path => !used.Contains( path ) && !beforeFiles.Contains( path ) ) )
        {
            yield return ( null, path );
        }
    }

    /// <summary>The XHTML documents and stylesheets of a book in reading order, then the stylesheets.</summary>
    private static string[] Sources( Book? book ) => book is null ? [] : [ .. book.AllDocuments.Select( document => document.Path ).Concat( book.StylesheetPaths ).Distinct( StringComparer.Ordinal ) ];
}
