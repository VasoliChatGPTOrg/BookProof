namespace BookProof.Core;

/// <summary>Offline RFC 5646 well-formedness and conventional casing; no registry lookup or culture mutation.</summary>
public static class LanguageTag
{
    private const int MaximumLength = 255;
    private static readonly string[] Grandfathered = [ "en-GB-oed",
        "i-ami",
        "i-bnn",
        "i-default",
        "i-enochian",
        "i-hak",
        "i-klingon",
        "i-lux",
        "i-mingo",
        "i-navajo",
        "i-pwn",
        "i-tao",
        "i-tay",
        "i-tsu",
        "sgn-BE-FR",
        "sgn-BE-NL",
        "sgn-CH-DE",
        "art-lojban",
        "cel-gaulish",
        "no-bok",
        "no-nyn",
        "zh-guoyu",
        "zh-hakka",
        "zh-min",
        "zh-min-nan",
        "zh-xiang" ];

    public static string Normalize( string value )
    {
        if ( value.Length > MaximumLength )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.LanguageTagLengthLimit, MaximumLength ) );
        }

        if ( value.Length < 1 || value != value.Trim() )
        {
            throw Invalid();
        }

        if ( Grandfathered.FirstOrDefault( tag => tag.Equals( value, StringComparison.OrdinalIgnoreCase ) ) is { } registered )
            return registered;
        var parts = value.Split( '-' );
        if ( parts.Any( part => part.Length is < 1 or > 8 || !part.All( AsciiAlphanumeric ) ) )
        {
            throw Invalid();
        }

        var result = new List<string>();
        var index = 0;
        if ( parts[ 0 ].Equals( "x", StringComparison.OrdinalIgnoreCase ) )
        {
            if ( parts.Length < 2 )
            {
                throw Invalid();
            }

            return string.Join( '-', parts.Select( part => part.ToLowerInvariant() ) );
        }
        if ( parts[ 0 ].Length is < 2 or > 8 || !parts[ 0 ].All( AsciiLetter ) )
        {
            throw Invalid();
        }

        result.Add( parts[ index ++ ].ToLowerInvariant() );
        if ( parts[ 0 ].Length <= 3 )
        {
            for ( var count = 0; count < 3 && index < parts.Length && parts[ index ].Length == 3 && parts[ index ].All( AsciiLetter ); count ++ )
            {
                result.Add( parts[ index ++ ].ToLowerInvariant() );
            }
        }

        if ( index < parts.Length && parts[ index ].Length == 4 && parts[ index ].All( AsciiLetter ) )
        {
            var script = parts[ index ++ ].ToLowerInvariant();
            result.Add( char.ToUpperInvariant( script[ 0 ] ) + script[ 1 .. ] );
        }
        if ( index < parts.Length && ( parts[ index ].Length == 2 && parts[ index ].All( AsciiLetter ) || parts[ index ].Length == 3 && parts[ index ].All( char.IsAsciiDigit ) ) )
        {
            result.Add( parts[ index ++ ].ToUpperInvariant() );
        }

        var variants = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        while ( index < parts.Length && ( parts[ index ].Length >= 5 || parts[ index ].Length == 4 && char.IsAsciiDigit( parts[ index ][ 0 ] ) ) )
        {
            if ( !variants.Add( parts[ index ] ) )
            {
                throw Invalid();
            }

            result.Add( parts[ index ++ ].ToLowerInvariant() );
        }
        var extensions = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        while ( index < parts.Length && parts[ index ].Length == 1 && !parts[ index ].Equals( "x", StringComparison.OrdinalIgnoreCase ) )
        {
            if ( !extensions.Add( parts[ index ] ) )
            {
                throw Invalid();
            }

            result.Add( parts[ index ++ ].ToLowerInvariant() );
            var start = index;
            while ( index < parts.Length && parts[ index ].Length >= 2 )
            {
                result.Add( parts[ index ++ ].ToLowerInvariant() );
            }

            if ( index == start )
            {
                throw Invalid();
            }
        }
        if ( index < parts.Length && parts[ index ].Equals( "x", StringComparison.OrdinalIgnoreCase ) )
        {
            result.Add( "x" );
            if ( ++ index == parts.Length )
            {
                throw Invalid();
            }

            while ( index < parts.Length )
            {
                result.Add( parts[ index ++ ].ToLowerInvariant() );
            }
        }
        if ( index != parts.Length )
        {
            throw Invalid();
        }

        return string.Join( '-', result );
    }

    private static bool AsciiLetter( char value ) => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    private static bool AsciiAlphanumeric( char value ) => AsciiLetter( value ) || char.IsAsciiDigit( value );

    private static InvalidDataException Invalid() => new( ErrorText.InvalidLanguageTag );
}
