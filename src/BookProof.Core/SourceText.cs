using System.Xml;

namespace BookProof.Core;

internal static class SourceText
{
    internal static XmlReader ReadXml( string source )=>XmlReader.Create( new StringReader( source ),
        new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        } );

    internal static int[ ] LineStarts( string source, CancellationToken ct = default )
    {
        var lines = new List<int>
        {
            0
        };
        for ( var index = 0; index < source.Length; index ++ )
        {
            if ( ( index & 4095 ) == 0 )
            {
                ct.ThrowIfCancellationRequested( );
            }

            if ( source[ index ] == '\r' )
            {
                if ( index + 1 < source.Length && source[ index + 1 ] == '\n' )
                {
                    index ++;
                }

                lines.Add( index + 1 );
            }
            else if ( source[ index ] == '\n' )
            {
                lines.Add( index + 1 );
            }
        }
        return lines.ToArray( );
    }
}
