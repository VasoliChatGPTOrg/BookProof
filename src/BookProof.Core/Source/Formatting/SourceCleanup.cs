using System.Xml;

namespace Vipl.BookProof.Core;

public sealed record SourceCleanupOptions( bool RemoveEmptyClasses = true, bool DeduplicateClasses = false, bool SemanticEmphasis = false );

public sealed record SourceCleanupChange( int Start, int Length, string Before, string After, string Description )
{
    /// <summary>Why the author should review this change, or this place left unchanged, before relying on it; null when it is certain.</summary>
    public string? Warning { get; init; }
}

public sealed record SourceCleanupPreview( string Before, string After, IReadOnlyList<SourceCleanupChange> Changes )
{
    /// <summary>
    /// Places the preview leaves as written because any change there would be a guess, such as an unpaired quotation mark or a foreign
    /// word, in source order; each keeps its source text as both Before and After and gives the reason in its warning.
    /// </summary>
    public ImmutableArray<SourceCleanupChange> Unchanged { get; init; } = [];

    /// <summary>Applies edits to an XHTML source and refuses a result that is not well-formed XHTML.</summary>
    internal static SourceCleanupPreview Apply( string source, IEnumerable<SourceCleanupChange> edits, CancellationToken cancellationToken = default )
    {
        var changes = edits.OrderBy( edit => edit.Start ).ToImmutableArray();
        var updated = SourceText.ApplyEdits( source, changes.Select( edit => ( edit.Start, edit.Length, edit.After ) ), cancellationToken );
        return new( source, updated, changes );
    }

    /// <summary>Applies edits to any text source, such as CSS or a package document, without treating the result as XHTML.</summary>
    internal static SourceCleanupPreview Splice( string source, IEnumerable<SourceCleanupChange> edits, CancellationToken cancellationToken = default )
    {
        var changes = edits.OrderBy( edit => edit.Start ).ToImmutableArray();
        var updated = SourceText.Splice( source, changes.Select( edit => ( edit.Start, edit.Length, edit.After ) ), cancellationToken );
        return new( source, updated, changes );
    }

    public SourceCleanupPreview SelectChanges( IReadOnlySet<int> selectedStarts ) =>
        Apply( Before, Changes.Where( change => selectedStarts.Contains( change.Start ) ) ) with
        {
            Unchanged = Unchanged
        };

    public int MapOffset( int offset )
    {
        var delta = 0;
        foreach ( var change in Changes )
        {
            if ( offset < change.Start )
                break;
            if ( offset < change.Start + change.Length )
                return change.Start + delta + Math.Min( offset - change.Start, change.After.Length );
            delta += change.After.Length - change.Length;
        }
        return Math.Clamp( offset + delta, 0, After.Length );
    }
}

/// <summary>Propose opt-in lexical edits; preserve every byte outside the listed ranges.</summary>
public static class SourceCleanup
{
    public static SourceCleanupPreview Preview( string source, SourceCleanupOptions options, CancellationToken cancellationToken = default )
        => Preview( source, options, 0, source.Length, cancellationToken );

    public static SourceCleanupPreview Preview( string source, SourceCleanupOptions options, int start, int end, CancellationToken cancellationToken = default )
    {
        SourceStructure.CheckRange( source, start, end, cancellationToken );
        var result = SourceCleanupPreview.Apply( source, Changes( source, options, start, end, cancellationToken ), cancellationToken );
        if ( !TextEvents( source ).SequenceEqual( TextEvents( result.After ) ) )
        {
            throw new InvalidDataException( ErrorText.CleanupWouldChangeTextContentSourceWasRetained );
        }

        return result;
    }

    private static IEnumerable<SourceCleanupChange> Changes( string source, SourceCleanupOptions options, int start, int end, CancellationToken cancellationToken )
    {
        foreach ( var element in SourceXml.Read( source, cancellationToken ) )
        {
            if ( element.Namespace != XmlNamespaces.Xhtml )
                continue;
            if ( options.SemanticEmphasis && element.Start >= start && element.End <= end && element.Local is HtmlTags.Bold or HtmlTags.Italic )
            {
                var semantic = element.Local == HtmlTags.Bold ? HtmlTags.Strong : HtmlTags.Emphasis;
                var prefixEnd = element.Name.IndexOf( ':' ) + 1;
                var renamed = element.Name[ .. prefixEnd ] + semantic;
                var reason = ErrorText.Format( ErrorText.SemanticEmphasisRename, element.Name, renamed );
                yield return RenameAt( element.NameStart );
                if ( !element.Empty )
                {
                    yield return RenameAt( element.CloseStart + "</".Length );
                }

                SourceCleanupChange RenameAt( int offset )
                {
                    if ( !source.AsSpan( offset ).StartsWith( element.Name, StringComparison.Ordinal ) )
                    {
                        throw new InvalidDataException( ErrorText.CannotLocateTheExactSourceTagCleanupWasCancelled );
                    }
                    return new( offset, element.Name.Length, element.Name, renamed, reason );
                }
            }

            var attribute = element.Attributes.FirstOrDefault( item => item.Name == MarkupAttributes.Class && item.Namespace.Length == 0 );
            if ( attribute is null || attribute.Start < start || attribute.End > end )
                continue;
            var parts = attribute.Value.Split( [ ' ', '\t', '\r', '\n' ], StringSplitOptions.RemoveEmptyEntries );
            var unique = parts.Distinct( StringComparer.Ordinal ).ToArray();
            var empty = options.RemoveEmptyClasses && parts.Length == 0;
            var duplicate = options.DeduplicateClasses && unique.Length < parts.Length;
            if ( !empty && !duplicate )
                continue;

            var quote = source[ attribute.ValueStart - 1 ];
            var replacement = empty ? "" : $"{MarkupAttributes.Class}={quote}{string.Join( " ", unique )}{quote}";
            yield return new( attribute.Start, attribute.End - attribute.Start, source[ attribute.Start .. attribute.End ], replacement,
                empty ? ErrorText.RemoveEmptyClass : ErrorText.RemoveRepeatedClassTokens );
        }
    }

    private static IEnumerable<( XmlNodeType, string )> TextEvents( string source )
    {
        using var reader = SourceText.ReadXml( source );
        while ( reader.Read() )
        {
            if ( reader.NodeType is XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA )
            {
                yield return ( reader.NodeType, reader.Value );
            }
        }
    }
}
