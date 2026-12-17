using System.Text;
using System.Xml;

namespace Vipl.BookProof.BookModel;

/// <summary>Immutable resource facts survive snapshots; a later edit reparses only changed markup.</summary>
internal sealed class ClassReferenceIndex
{
    internal sealed record Entry( ImmutableArray<byte> Source, ImmutableDictionary<string, int> Classes, bool Uncertain );

    internal sealed record Snapshot( ImmutableDictionary<string, Entry> Resources, ImmutableDictionary<string, int> Counts,
        ImmutableArray<string> UncertainResources );

    private Snapshot? _current;

    internal Snapshot? Capture( ImmutableDictionary<string, ImmutableArray<byte>> resources, string? packagePath,
        IReadOnlySet<string> documents, CancellationToken ct ) => _current is null ? null : Refresh( resources, packagePath, documents, ct );

    internal void Restore( Snapshot? snapshot ) => _current = snapshot;

    internal Snapshot Refresh( ImmutableDictionary<string, ImmutableArray<byte>> resources, string? packagePath,
        IReadOnlySet<string> documents, CancellationToken ct )
    {
        var entries = ( _current?.Resources ?? ImmutableDictionary.Create<string, Entry>( StringComparer.Ordinal ) ).ToBuilder();
        var counts = ( _current?.Counts ?? ImmutableDictionary.Create<string, int>( StringComparer.Ordinal ) ).ToBuilder();
        foreach ( var ( path, entry ) in entries.ToArray() )
        {
            if ( resources.ContainsKey( path ) )
                continue;
            Adjust( counts, entry.Classes, - 1 );
            entries.Remove( path );
        }
        foreach ( var ( path, bytes ) in resources )
        {
            ct.ThrowIfCancellationRequested();
            if ( entries.TryGetValue( path, out var previous ) && previous.Source == bytes )
                continue;
            if ( previous is null && !MarkupResource( path, bytes, packagePath, documents ) )
                continue;
            if ( previous is not null && previous.Source.AsSpan().SequenceEqual( bytes.AsSpan() ) )
            {
                entries[ path ] = previous with
                {
                    Source = bytes
                };
                continue;
            }
            var replacement = Read( bytes, ct );
            if ( previous is not null )
            {
                Adjust( counts, previous.Classes, - 1 );
            }
            Adjust( counts, replacement.Classes, 1 );
            entries[ path ] = replacement;
        }
        _current = new( entries.ToImmutable(),
            counts.ToImmutable(),
            [ .. entries.Where( pair => pair.Value.Uncertain ).Select( pair => pair.Key ).Order( StringComparer.Ordinal ) ] );
        return _current;
    }

    private static bool MarkupResource( string path, ImmutableArray<byte> source, string? packagePath, IReadOnlySet<string> documents )
    {
        if ( documents.Contains( path ) )
            return true;
        if ( path == packagePath || path == EpubFormat.ContainerPath || path.EndsWith( EpubFormat.NcxExtension, StringComparison.OrdinalIgnoreCase ) )
            return false;
        var extension = Path.GetExtension( path ).ToLowerInvariant();
        if ( extension is EpubFormat.SvgExtension or EpubFormat.XmlExtension )
            return true;
        // Unknown XML resources may contain SVG or XHTML classes even when their extension is unusual.
        var prefix = source.AsSpan();
        if ( prefix.StartsWith( Encoding.UTF8.Preamble ) )
        {
            prefix = prefix[ Encoding.UTF8.Preamble.Length .. ];
        }
        return prefix.TrimStart( " \t\r\n"u8 ).StartsWith( "<"u8 )
            || prefix.StartsWith( Encoding.Unicode.Preamble ) || prefix.StartsWith( Encoding.BigEndianUnicode.Preamble )
            || prefix.StartsWith( Encoding.UTF32.Preamble ) || WideXmlPrefix( prefix );
    }

    // An unknown wide-encoded XML resource must enter the index even if decoding later makes its references uncertain.
    private static bool WideXmlPrefix( ReadOnlySpan<byte> source ) => source.StartsWith<byte>( [ 0, 0, 0xfe, 0xff ] )
        || source.Length >= 4 && ( source[ 0 ] == 0 && XmlOpeningByte( source[ 1 ] )
            || source[ 1 ] == 0 && XmlOpeningByte( source[ 0 ] )
            || source[ 0 ] == 0 && source[ 1 ] == 0 && source[ 2 ] == 0 && XmlOpeningByte( source[ 3 ] ) );

    private static bool XmlOpeningByte( byte value ) => value is ( byte ) '<' or ( byte ) ' ' or ( byte ) '\t' or ( byte ) '\r' or ( byte ) '\n';

    private static Entry Read( ImmutableArray<byte> source, CancellationToken ct )
    {
        var classes = ImmutableDictionary.CreateBuilder<string, int>( StringComparer.Ordinal );
        var uncertain = false;
        try
        {
            using var reader = SourceText.ReadXml( Book.Decode( source ) );
            while ( reader.Read() )
            {
                ct.ThrowIfCancellationRequested();
                if ( reader.NodeType != XmlNodeType.Element )
                    continue;
                uncertain |= reader.LocalName.Equals( HtmlTags.Script, StringComparison.OrdinalIgnoreCase );
                if ( !reader.MoveToFirstAttribute() )
                    continue;
                do
                {
                    uncertain |= reader.LocalName.StartsWith( MarkupAttributes.EventHandlerPrefix, StringComparison.OrdinalIgnoreCase );
                    if ( !reader.LocalName.Equals( MarkupAttributes.Class, StringComparison.OrdinalIgnoreCase ) )
                        continue;
                    foreach ( var token in reader.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) )
                    {
                        classes[ token ] = classes.GetValueOrDefault( token ) + 1;
                    }
                } while ( reader.MoveToNextAttribute() );
                reader.MoveToElement();
            }
        }
        catch ( Exception error ) when ( error is XmlException or InvalidDataException or ArgumentException )
        {
            uncertain = true;
        }
        return new( source, classes.ToImmutable(), uncertain );
    }

    private static void Adjust( ImmutableDictionary<string, int>.Builder totals, IReadOnlyDictionary<string, int> changes, int sign )
    {
        foreach ( var ( token, count ) in changes )
        {
            var result = totals.GetValueOrDefault( token ) + count * sign;
            if ( result == 0 )
            {
                totals.Remove( token );
            }
            else
            {
                totals[ token ] = result;
            }
        }
    }
}
