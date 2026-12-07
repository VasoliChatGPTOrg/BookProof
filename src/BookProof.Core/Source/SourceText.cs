using System.Text;
using System.Xml;

namespace Vipl.BookProof.Core;

internal static class SourceText
{
    private const int CancellationPollMask = 4095;

    internal static bool SplitsSurrogate( string source, int offset ) => offset > 0 && offset < source.Length
        && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] );

    internal static int LineEnd( string source, int[] starts, int index )
    {
        var end = index + 1 < starts.Length ? starts[ index + 1 ] : source.Length;
        while ( end > starts[ index ] && source[ end - 1 ] is '\r' or '\n' )
        {
            end --;
        }

        return end;
    }

    internal static ( int Line, int Column ) CoordinatesAt( int[] starts, int offset )
    {
        var index = Array.BinarySearch( starts, offset );
        if ( index < 0 )
        {
            index = ~ index - 1;
        }

        return ( index + 1, offset - starts[ index ] + 1 );
    }

    internal static string ApplyEdits( string source, IEnumerable<( int Start, int Length, string Text )> ordered, CancellationToken cancellationToken = default )
    {
        var updated = Splice( source, ordered, cancellationToken );
        SourceBuffer.ValidateXhtml( updated );
        return updated;
    }

    internal static string Splice( string source, IEnumerable<( int Start, int Length, string Text )> ordered, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new StringBuilder( source.Length );
        var consumed = 0;
        foreach ( var ( start, length, text ) in ordered )
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Append( source.AsSpan( consumed, start - consumed ) ).Append( text );
            consumed = start + length;
        }
        result.Append( source.AsSpan( consumed ) );
        return result.ToString();
    }

    internal static XmlReader ReadXml( string source ) => XmlReader.Create( new StringReader( source ),
        new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        } );

    internal static int[] LineStarts( string source, CancellationToken ct = default )
    {
        List<int> lines = [ 0 ];
        for ( var index = 0; index < source.Length; index ++ )
        {
            if ( ( index & CancellationPollMask ) == 0 )
            {
                ct.ThrowIfCancellationRequested();
            }

            switch ( source[ index ] )
            {
                case '\r':
                    if ( index + 1 < source.Length && source[ index + 1 ] == '\n' )
                    {
                        index ++;
                    }

                    lines.Add( index + 1 );
                    break;
                case '\n':
                    lines.Add( index + 1 );
                    break;
            }
        }
        return [ .. lines ];
    }
}
