using System.Globalization;

namespace Vipl.BookProof.References;

/// <summary>
/// The portable identifier of a reference source (#686, runner decision of 2026-12-18): a URN that names the printed edition whose
/// pagination a scheme records, written as the EPUB Accessibility 1.1 <c>pageBreakSource</c> of an exported page list. Only three forms
/// are accepted, so a page source is never claimed from free text: <c>urn:isbn:</c> with a valid ISBN-10 or ISBN-13 (stored as ISBN-13,
/// digits only), <c>urn:oclc:</c> with an OCLC number, and <c>urn:uuid:</c> with a UUID (stored in lower case).
/// </summary>
public static class ReferenceSourceIdentifier
{
    private const string IsbnPrefix = "urn:isbn:", OclcPrefix = "urn:oclc:", UuidPrefix = "urn:uuid:";
    private const string BooklandPrefix = "978";
    private const int Isbn10Length = 10, Isbn13Length = 13, MaximumOclcDigits = 16;

    /// <summary>The identifier in its stored form, or null where the text is none of the accepted URNs.</summary>
    public static string? Normalize( string? text )
    {
        var value = text?.Trim();
        if ( string.IsNullOrEmpty( value ) )
            return null;
        if ( value.StartsWith( IsbnPrefix, StringComparison.OrdinalIgnoreCase ) )
            return Isbn13( value[ IsbnPrefix.Length .. ] ) is { } isbn ? IsbnPrefix + isbn : null;
        if ( !value.StartsWith( OclcPrefix, StringComparison.OrdinalIgnoreCase ) )
        {
            return value.StartsWith( UuidPrefix, StringComparison.OrdinalIgnoreCase ) && Guid.TryParseExact( value[ UuidPrefix.Length .. ], "D", out var uuid )
                ? UuidPrefix + uuid.ToString( "D", CultureInfo.InvariantCulture )
                : null;
        }

        var number = value[ OclcPrefix.Length .. ];
        return number.Length is > 0 and <= MaximumOclcDigits && number.All( char.IsAsciiDigit ) ? OclcPrefix + number : null;
    }

    /// <summary>Whether the text is an identifier in its stored form, as a library entry must state it.</summary>
    public static bool IsStored( string text ) => Normalize( text ) == text;

    /// <summary>The ISBN-13 digits of an ISBN-10 or ISBN-13 with hyphens or spaces between its groups, or null where its check digit is wrong.</summary>
    private static string? Isbn13( string text )
    {
        var characters = text.Where( character => character is not ( '-' or ' ' ) ).ToArray();
        if ( characters.Length == Isbn13Length && characters.All( char.IsAsciiDigit ) )
        {
            var digits = new string( characters );
            return CheckDigit13( digits[ .. 12 ] ) == digits[ 12 ] ? digits : null;
        }

        if ( characters.Length != Isbn10Length || !characters[ .. 9 ].All( char.IsAsciiDigit ) || characters[ 9 ] is not ( >= '0' and <= '9' or 'X' or 'x' ) )
            return null;

        var sum = 0;
        for ( var index = 0; index < Isbn10Length; index ++ )
        {
            var value = characters[ index ] is 'X' or 'x' ? 10 : characters[ index ] - '0';
            sum += value * ( Isbn10Length - index );
        }

        if ( sum % 11 != 0 )
            return null;

        var body = BooklandPrefix + new string( characters[ .. 9 ] );
        return body + CheckDigit13( body );
    }

    private static char CheckDigit13( string twelve )
    {
        var sum = twelve.Select( ( digit, index ) => ( digit - '0' ) * ( index % 2 == 0 ? 1 : 3 ) ).Sum();
        return ( char ) ( '0' + ( 10 - sum % 10 ) % 10 );
    }
}
