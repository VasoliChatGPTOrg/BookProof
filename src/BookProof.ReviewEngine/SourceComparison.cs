namespace Vipl.BookProof.ReviewEngine;

public enum SourceLineKind
{
    Same, Removed, Added
}

/// <summary>A line of a source comparison with its line number on each side it belongs to.</summary>
public sealed record SourceDiffLine( SourceLineKind Kind, int? BeforeLine, int? AfterLine, string Text );

/// <summary>
/// The line comparison of one XHTML or CSS source. A file only one side has lists all its lines as added or removed;
/// <see cref="Changes"/> are the positions where a run of changed lines starts. Two comparisons are equal when their paths,
/// lines and change positions are equal.
/// </summary>
public sealed record SourceFileComparison( string? BeforePath, string? AfterPath, ImmutableArray<SourceDiffLine> Lines )
{
    public string Path => AfterPath ?? BeforePath ?? "";

    public ImmutableArray<int> Changes { get; } = ChangeStarts( Lines );

    public bool Equals( SourceFileComparison? other ) => other is not null && BeforePath == other.BeforePath && AfterPath == other.AfterPath &&
        ContentEquality.Same( Lines, other.Lines ) && ContentEquality.Same( Changes, other.Changes );

    public override int GetHashCode() => HashCode.Combine( BeforePath, AfterPath, ContentEquality.Hash( Lines ), ContentEquality.Hash( Changes ) );

    private static ImmutableArray<int> ChangeStarts( ImmutableArray<SourceDiffLine> lines ) => [ .. Enumerable.Range( 0, lines.Length )
        .Where( index => lines[ index ].Kind != SourceLineKind.Same && ( index == 0 || lines[ index - 1 ].Kind == SourceLineKind.Same ) ) ];
}

/// <summary>Aligns source lines for file previews, replacements and comparisons.</summary>
public static class SourceComparison
{
    /// <summary>Above this many line pairs the changed middle of a file is shown as removed and added lines instead of aligned.</summary>
    private const long MaximumAlignedCells = 4_000_000;

    /// <summary>The line comparison of one file's source before and after a change that kept its path.</summary>
    public static SourceFileComparison CompareSource( string path, string before, string after, CancellationToken ct = default ) =>
        CompareSource( path, before, path, after, ct );

    /// <summary>A missing path means that side has no lines, even when the other file is empty.</summary>
    public static SourceFileComparison CompareSource( string? beforePath, string before, string? afterPath, string after, CancellationToken ct ) =>
        new( beforePath, afterPath, Diff( Lines( before, beforePath is not null ), Lines( after, afterPath is not null ), ct ) );

    /// <summary>The source lines of a file, without line terminators.</summary>
    private static string[] Lines( string source, bool exists ) => exists ? source.ReplaceLineEndings( "\n" ).Split( '\n' ) : [];

    /// <summary>Aligns the lines by their longest common subsequence after the common start and end.</summary>
    private static ImmutableArray<SourceDiffLine> Diff( string[] before, string[] after, CancellationToken ct )
    {
        var prefix = 0;
        while ( prefix < before.Length && prefix < after.Length && before[ prefix ] == after[ prefix ] )
        {
            prefix ++;
        }

        var suffix = 0;
        while ( suffix < before.Length - prefix && suffix < after.Length - prefix && before[ ^ ( suffix + 1 ) ] == after[ ^ ( suffix + 1 ) ] )
        {
            suffix ++;
        }

        var lines = ImmutableArray.CreateBuilder<SourceDiffLine>();
        for ( var index = 0; index < prefix; index ++ )
        {
            lines.Add( new( SourceLineKind.Same, index + 1, index + 1, before[ index ] ) );
        }

        Middle( before, after, prefix, before.Length - suffix, prefix, after.Length - suffix, lines, ct );
        for ( var index = 0; index < suffix; index ++ )
        {
            var beforeIndex = before.Length - suffix + index;
            var afterIndex = after.Length - suffix + index;
            lines.Add( new( SourceLineKind.Same, beforeIndex + 1, afterIndex + 1, before[ beforeIndex ] ) );
        }

        return lines.ToImmutable();
    }

    private static void Middle( string[] before, string[] after, int beforeStart, int beforeEnd, int afterStart, int afterEnd, ImmutableArray<SourceDiffLine>.Builder lines, CancellationToken ct )
    {
        var rows = beforeEnd - beforeStart;
        var columns = afterEnd - afterStart;
        if ( ( long ) rows * columns > MaximumAlignedCells )
        {
            for ( var index = beforeStart; index < beforeEnd; index ++ )
            {
                lines.Add( new( SourceLineKind.Removed, index + 1, null, before[ index ] ) );
            }

            for ( var index = afterStart; index < afterEnd; index ++ )
            {
                lines.Add( new( SourceLineKind.Added, null, index + 1, after[ index ] ) );
            }

            return;
        }

        // Lengths of the longest common subsequence of each pair of suffixes.
        var common = new int[ rows + 1, columns + 1 ];
        for ( var row = rows - 1; row >= 0; row -- )
        {
            ct.ThrowIfCancellationRequested();
            for ( var column = columns - 1; column >= 0; column -- )
            {
                common[ row, column ] = before[ beforeStart + row ] == after[ afterStart + column ] ? common[ row + 1, column + 1 ] + 1 : Math.Max( common[ row + 1, column ], common[ row, column + 1 ] );
            }
        }

        var ( removed, added ) = ( 0, 0 );
        while ( removed < rows || added < columns )
        {
            if ( removed < rows && added < columns && before[ beforeStart + removed ] == after[ afterStart + added ] )
            {
                lines.Add( new( SourceLineKind.Same, beforeStart + removed + 1, afterStart + added + 1, before[ beforeStart + removed ] ) );
                ( removed, added ) = ( removed + 1, added + 1 );
            }
            else if ( removed < rows && ( added == columns || common[ removed + 1, added ] >= common[ removed, added + 1 ] ) )
            {
                // Removed lines come before the added lines that replace them.
                lines.Add( new( SourceLineKind.Removed, beforeStart + removed + 1, null, before[ beforeStart + removed ] ) );
                removed ++;
            }
            else
            {
                lines.Add( new( SourceLineKind.Added, null, afterStart + added + 1, after[ afterStart + added ] ) );
                added ++;
            }
        }
    }
}
