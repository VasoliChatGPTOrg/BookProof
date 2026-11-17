using System.Text;
using System.Xml;

namespace BookProof.Core;

public sealed record SourceCleanupOptions( bool RemoveEmptyClasses = true, bool DeduplicateClasses = false, bool SemanticEmphasis = false );
public sealed record SourceCleanupChange( int Start, int Length, string Before, string After, string Description );
public sealed record SourceCleanupPreview( string Before, string After, IReadOnlyList<SourceCleanupChange> Changes )
{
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
    public static SourceCleanupPreview Preview( string source, SourceCleanupOptions options )
    {
        SourceBuffer.ValidateXhtml( source );
        var changes = new List<SourceCleanupChange>( );
        var lines = SourceText.LineStarts( source );
        using var reader = SourceText.ReadXml( source );
        int Offset( )
        {
            var info = ( IXmlLineInfo ) reader;
            return lines[ info.LineNumber - 1 ] + info.LinePosition - 1;
        }
        while ( reader.Read( ) )
        {
            if ( reader.NamespaceURI != "http://www.w3.org/1999/xhtml" || reader.NodeType is not ( XmlNodeType.Element or XmlNodeType.EndElement ) )
                continue;
            if ( options.SemanticEmphasis && reader.LocalName is "b" or "i" )
            {
                var start = Offset( );
                var name = reader.Name;
                var local = reader.LocalName == "b" ? "strong":"em";
                var renamed = reader.Prefix.Length > 0 ? reader.Prefix + ":" + local:local;
                if ( ! source.AsSpan( start ).StartsWith( name, StringComparison.Ordinal ) )
                {
                    throw new InvalidDataException( "Cannot locate the exact source tag; cleanup was cancelled." );
                }

                changes.Add( new( start, name.Length, name, renamed, "Rename " + name + " to " + renamed + " (semantic emphasis; CSS selectors may change)" ) );
            }
            if ( reader.NodeType != XmlNodeType.Element )
                continue;
            for ( var a = 0; a < reader.AttributeCount; a ++ )
            {
                reader.MoveToAttribute( a );
                if ( reader.Name != "class" || reader.NamespaceURI.Length > 0 )
                    continue;
                var parts = reader.Value.Split( new[ ]
                {
                    ' ',
                    '\t',
                    '\r',
                    '\n'
                }, StringSplitOptions.RemoveEmptyEntries );
                var unique = parts.Distinct( StringComparer.Ordinal ).ToArray( );
                var empty = options.RemoveEmptyClasses && parts.Length == 0;
                var duplicate = options.DeduplicateClasses && unique.Length < parts.Length;
                if ( ! empty && ! duplicate )
                    continue;
                var start = Offset( );
                var equals = source.IndexOf( '=', start );
                var quote = equals + 1;
                while ( char.IsWhiteSpace( source[ quote ] ) )
                {
                    quote ++;
                }

                var end = source.IndexOf( source[ quote ], quote + 1 ) + 1;
                var old = source[ start .. end ];
                var replacement = empty ? "":"class=" + source[ quote ] + string.Join( " ", unique ) + source[ quote ];
                changes.Add( new( start, end - start, old, replacement, empty ? "Remove empty class attribute (attribute selectors may change)":"Remove repeated class tokens (exact-value selectors may change)" ) );
            }
            reader.MoveToElement( );
        }
        changes.Sort( ( a, b )=>a.Start.CompareTo( b.Start ) );
        var output = new StringBuilder( source );
        foreach ( var change in changes.AsEnumerable( ).Reverse( ) )
        {
            output.Remove( change.Start, change.Length ).Insert( change.Start, change.After );
        }

        var result = output.ToString( );
        SourceBuffer.ValidateXhtml( result );
        if ( ! TextEvents( source ).SequenceEqual( TextEvents( result ) ) )
        {
            throw new InvalidDataException( "Cleanup would change text content; source was retained." );
        }

        return new( source, result, changes );
    }
    private static IEnumerable<( XmlNodeType, string )> TextEvents( string source )
    {
        using var reader = SourceText.ReadXml( source );
        while ( reader.Read( ) )
        {
            if ( reader.NodeType is XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA )
            {
                yield return ( reader.NodeType, reader.Value );
            }
        }
    }
}
