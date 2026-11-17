using System.Xml;

namespace BookProof.Core;

/// <summary>A UTF-16 source range reported against one exact draft, with one-based editor coordinates.</summary>
public sealed record SourceDiagnostic( int Offset, int Length, int Line, int Column, string Rule, string Message )
{
    public static SourceDiagnostic Syntax( string source, XmlException error ) => At( source, error.LineNumber, error.LinePosition, "XHTML syntax", error.Message );
    public static SourceDiagnostic Root( string source, string message )
    {
        using var reader = SourceText.ReadXml( source );
        reader.MoveToContent();
        var info = ( IXmlLineInfo ) reader;
        var diagnostic = At( source, info.LineNumber, Math.Max( 1, info.LinePosition - 1 ), "XHTML root", message );
        return diagnostic with
        {
            Length = SourceFormatting.TagEnd( source, diagnostic.Offset ) - diagnostic.Offset
        };
    }
    private static SourceDiagnostic At( string source, int line, int column, string rule, string message )
    {
        var starts = new List<int>
        {
            0
        };
        for ( var i = 0; i < source.Length; i ++ )
        {
            if ( source[ i ] == '\r' )
            {
                if ( i + 1 < source.Length && source[ i + 1 ] == '\n' )
                {
                    i ++;
                }

                starts.Add( i + 1 );
            }
            else if ( source[ i ] == '\n' )
            {
                starts.Add( i + 1 );
            }
        }

        var index = Math.Clamp( line - 1, 0, starts.Count - 1 );
        var end = index + 1 < starts.Count ? starts[ index + 1 ]:source.Length;
        while ( end > starts[ index ] && source[ end - 1 ] is '\r' or '\n' )
        {
            end --;
        }

        var offset = Math.Clamp( starts[ index ] + Math.Max( 0, column - 1 ), starts[ index ], end );
        if ( offset > starts[ index ] && offset < source.Length && char.IsLowSurrogate( source[ offset ] ) && char.IsHighSurrogate( source[ offset - 1 ] ) )
        {
            offset --;
        }

        var finish = offset;
        while ( finish < end && ( char.IsLetterOrDigit( source[ finish ] ) || source[ finish ] is '_' or ':' or '-' or '.' ) )
        {
            finish ++;
        }

        if ( finish == offset && offset < source.Length )
        {
            finish = offset + ( char.IsHighSurrogate( source[ offset ] ) && offset + 1 < source.Length && char.IsLowSurrogate( source[ offset + 1 ] ) ? 2:1 );
        }

        return new( offset, finish - offset, index + 1, offset - starts[ index ] + 1, rule, message );
    }
}
