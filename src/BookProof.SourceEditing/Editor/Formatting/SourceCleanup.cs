using System.Xml;

namespace Vipl.BookProof.SourceEditing;

public sealed record SourceCleanupOptions( bool RemoveEmptyClasses = true, bool DeduplicateClasses = false, bool SemanticEmphasis = false );

/// <summary>Propose opt-in lexical edits; preserve every byte outside the listed ranges.</summary>
public static class SourceCleanup
{
    public static SourceCleanupPreview Preview( string source, SourceCleanupOptions options, CancellationToken cancellationToken = default )
        => Preview( source, options, 0, source.Length, cancellationToken );

    public static SourceCleanupPreview Preview( string source, SourceCleanupOptions options, int start, int end, CancellationToken cancellationToken = default )
    {
        SourceStructure.CheckRange( source, start, end, cancellationToken );
        var result = SourceCleanupPreview.Apply( source, Changes( source, options, start, end, cancellationToken ), cancellationToken );
        return !TextEvents( source ).SequenceEqual( TextEvents( result.After ) )
            ? throw new InvalidDataException( SourceEditingErrors.CleanupWouldChangeTextContentSourceWasRetained )
            : result;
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
                var reason = ErrorText.Format( SourceEditingErrors.SemanticEmphasisRename, element.Name, renamed );
                yield return RenameAt( element.NameStart );
                if ( !element.Empty )
                {
                    yield return RenameAt( element.CloseStart + "</".Length );
                }

                SourceCleanupChange RenameAt( int offset )
                {
                    return !source.AsSpan( offset ).StartsWith( element.Name, StringComparison.Ordinal )
                        ? throw new InvalidDataException( SourceEditingErrors.CannotLocateTheExactSourceTagCleanupWasCancelled )
                        : new( offset, element.Name.Length, element.Name, renamed, reason );
                }
            }

            var attribute = element.Attributes.FirstOrDefault( item => item is { Name: MarkupAttributes.Class, Namespace.Length: 0 } );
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
                empty ? SourceEditingErrors.RemoveEmptyClass : SourceEditingErrors.RemoveRepeatedClassTokens );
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
