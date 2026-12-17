using DiffPlex;
using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.SourceModel;

/// <summary>
/// Line anchors retain unchanged CSS rules; character refinement is bounded within each changed region. The mapped sources are
/// CSS and package documents, so their edits are spliced without XHTML validation.
/// </summary>
public static class SourceOffsetMapping
{
    private const int MaximumCharacterDiffLength = 16_384;

    public static ImmutableArray<SourceFileTransformation> MetadataChanges( ImmutableDictionary<string, ImmutableArray<byte>> before,
        Book book, CancellationToken ct )
    {
        var changes = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        foreach ( var pair in book.CaptureSourceResources( ct ).Where( pair => pair.Key == book.PackagePath
            || pair.Key.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) ) )
        {
            ct.ThrowIfCancellationRequested();
            var existed = before.TryGetValue( pair.Key, out var bytes );
            if ( existed && bytes.AsSpan().SequenceEqual( pair.Value.AsSpan() ) )
                continue;
            var previous = existed ? Book.Decode( bytes ) : "";
            var current = Book.Decode( pair.Value );
            if ( previous != current )
            {
                changes.Add( new( pair.Key, previous, current, [ Between( previous, current, ct ) ] ) );
            }
        }
        return changes.ToImmutable();
    }

    public static SourceCleanupPreview Between( string before, string after, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( before == after )
            return SourceCleanupPreview.Splice( before, [], ct );
        var changed = SourceText.ChangedRange( before, after );
        var oldLength = changed.Length + before.Length - after.Length;
        if ( oldLength + changed.Length <= MaximumCharacterDiffLength )
        {
            return SourceCleanupPreview.Splice( before, Refine( changed.Offset, before.Substring( changed.Offset, oldLength ),
                after.Substring( changed.Offset, changed.Length ) ), ct );
        }

        var original = Lines( before, ct );
        var updated = Lines( after, ct );
        var diff = new Differ().CreateCustomDiffs( before, after, false, text => text == before ? original.Tokens : updated.Tokens );
        ct.ThrowIfCancellationRequested();
        var changes = new List<SourceCleanupChange>();
        foreach ( var block in diff.DiffBlocks )
        {
            ct.ThrowIfCancellationRequested();
            var start = original.Offsets[ block.DeleteStartA ];
            var oldText = before[ start .. original.Offsets[ block.DeleteStartA + block.DeleteCountA ] ];
            var newText = after[ updated.Offsets[ block.InsertStartB ] .. updated.Offsets[ block.InsertStartB + block.InsertCountB ] ];
            if ( oldText.Length + newText.Length > MaximumCharacterDiffLength )
            {
                changes.Add( new( start, oldText.Length, oldText, newText, SourceModelErrors.OptimizationNormalizeClasses ) );
                continue;
            }
            changes.AddRange( Refine( start, oldText, newText ) );
        }
        return SourceCleanupPreview.Splice( before, changes, ct );

        IEnumerable<SourceCleanupChange> Refine( int start, string oldText, string newText )
        {
            var refined = new Differ().CreateCustomDiffs( oldText, newText, false, Characters );
            ct.ThrowIfCancellationRequested();
            return refined.DiffBlocks.Select( part => new SourceCleanupChange(
                start + part.DeleteStartA, part.DeleteCountA, oldText.Substring( part.DeleteStartA, part.DeleteCountA ),
                newText.Substring( part.InsertStartB, part.InsertCountB ), SourceModelErrors.OptimizationNormalizeClasses ) );
        }

        string[] Characters( string text )
        {
            var result = new string[ text.Length ];
            for ( var index = 0; index < text.Length; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                result[ index ] = text[ index ].ToString();
            }
            return result;
        }
    }

    private static ( string[] Tokens, int[] Offsets ) Lines( string text, CancellationToken ct )
    {
        var tokens = new List<string>();
        var offsets = new List<int> { 0 };
        while ( offsets[ ^ 1 ] < text.Length )
        {
            ct.ThrowIfCancellationRequested();
            var start = offsets[ ^ 1 ];
            var newline = text.IndexOf( '\n', start );
            var end = newline < 0 ? text.Length : newline + 1;
            tokens.Add( text[ start .. end ] );
            offsets.Add( end );
        }
        return ( [ .. tokens ], [ .. offsets ] );
    }
}
