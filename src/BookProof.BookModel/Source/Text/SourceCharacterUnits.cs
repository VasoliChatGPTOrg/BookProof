using AngleSharp.Html.Parser;

namespace Vipl.BookProof.BookModel;

internal readonly record struct SourceCharacterUnit( int Length, string? Decoded )
{
    internal int Characters => Decoded?.Length ?? 1;
}

/// <summary>Decoded XML/HTML character units with their original UTF-16 source lengths.</summary>
internal static class SourceCharacterUnits
{
    /// <summary>Longest character reference scanned for a terminating semicolon.</summary>
    private const int MaximumEntityLength = 40;

    internal static SourceCharacterUnit At( string source, int index, int end )
    {
        if ( source[ index ] == '\r' && index + 1 < end && source[ index + 1 ] == '\n' )
            return new( 2, "\n" );
        if ( source[ index ] != '&' )
            return new( 1, null );
        var semicolon = source.IndexOf( ';', index + 1, Math.Min( MaximumEntityLength, end - index - 1 ) );
        if ( semicolon < 0 )
            return new( 1, null );
        var entity = source[ index .. ( semicolon + 1 ) ];
        using var decoded = new HtmlParser().ParseDocument( entity );
        var value = decoded.Body?.TextContent ?? entity;
        return value == entity ? new( 1, null ) : new( entity.Length, value );
    }
}
