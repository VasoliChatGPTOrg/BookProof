using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.SourceModel;

/// <summary>Offline RFC 5646 well-formedness and conventional casing; no registry lookup or culture mutation.</summary>
public static class LanguageTag
{
    private const int MaximumLength = 255;
    private const int MaximumSubtagLength = 8;

    /// <summary>Only two- and three-letter primary languages take up to three extended language subtags.</summary>
    private const int MaximumExtensibleLanguageLength = 3;
    private const int MaximumExtendedLanguages = 3;
    private const string PrivateUsePrefix = "x";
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
            throw new InvalidDataException( ErrorText.Format( SourceModelErrors.LanguageTagLengthLimit, MaximumLength ) );
        }

        if ( value.Length < 1 || value != value.Trim() )
        {
            throw Invalid();
        }

        if ( Grandfathered.FirstOrDefault( tag => tag.Equals( value, StringComparison.OrdinalIgnoreCase ) ) is { } registered )
            return registered;
        var parts = value.Split( '-' );
        if ( parts.Any( part => part.Length is < 1 or > MaximumSubtagLength || !part.All( AsciiAlphanumeric ) ) )
        {
            throw Invalid();
        }

        return IsPrivateUseSingleton( parts[ 0 ] ) ? PrivateUseTag( parts ) : new SubtagReader( parts ).LanguageTag();
    }

    public static string? NormalizeOrNull( string? value )
    {
        if ( string.IsNullOrWhiteSpace( value ) )
            return null;
        try
        {
            return Normalize( value );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static string PrivateUseTag( string[] parts ) => parts.Length < 2 ? throw Invalid() : string.Join( '-', parts.Select( Lower ) );

    /// <summary>Reads the RFC 5646 langtag production in subtag order and applies conventional casing.</summary>
    private sealed class SubtagReader( string[] parts )
    {
        private readonly List<string> _canonical = [];
        private int _index;

        internal string LanguageTag()
        {
            ReadLanguage();
            ReadOptional( IsScript, TitleCase );
            ReadOptional( IsRegion, Upper );
            ReadVariants();
            ReadExtensions();
            ReadPrivateUse();
            return _index == parts.Length ? string.Join( '-', _canonical ) : throw Invalid();
        }

        private void ReadLanguage()
        {
            if ( !At( IsLanguage ) )
            {
                throw Invalid();
            }

            var mayExtend = Take( Lower ).Length <= MaximumExtensibleLanguageLength;
            for ( var count = 0; mayExtend && count < MaximumExtendedLanguages && At( IsExtendedLanguage ); count ++ )
            {
                Take( Lower );
            }
        }

        private void ReadOptional( Func<string, bool> matches, Func<string, string> canonical )
        {
            if ( At( matches ) )
            {
                Take( canonical );
            }
        }

        private void ReadVariants()
        {
            var variants = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            while ( At( IsVariant ) )
            {
                if ( !variants.Add( Take( Lower ) ) )
                {
                    throw Invalid();
                }
            }
        }

        /// <summary>Each singleton appears once and introduces at least one subtag of two or more characters.</summary>
        private void ReadExtensions()
        {
            var singletons = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
            while ( At( IsExtensionSingleton ) )
            {
                if ( !singletons.Add( Take( Lower ) ) || !At( IsExtensionSubtag ) )
                {
                    throw Invalid();
                }

                while ( At( IsExtensionSubtag ) )
                {
                    Take( Lower );
                }
            }
        }

        private void ReadPrivateUse()
        {
            if ( !At( IsPrivateUseSingleton ) )
                return;
            Take( Lower );
            if ( _index == parts.Length )
            {
                throw Invalid();
            }

            while ( _index < parts.Length )
            {
                Take( Lower );
            }
        }

        private bool At( Func<string, bool> matches ) => _index < parts.Length && matches( parts[ _index ] );

        private string Take( Func<string, string> canonical )
        {
            var subtag = parts[ _index ++ ];
            _canonical.Add( canonical( subtag ) );
            return subtag;
        }
    }

    private static bool IsLanguage( string subtag ) => subtag.Length >= 2 && subtag.All( AsciiLetter );

    private static bool IsExtendedLanguage( string subtag ) => subtag.Length == 3 && subtag.All( AsciiLetter );

    private static bool IsScript( string subtag ) => subtag.Length == 4 && subtag.All( AsciiLetter );

    private static bool IsRegion( string subtag ) => subtag.Length == 2 && subtag.All( AsciiLetter ) || subtag.Length == 3 && subtag.All( char.IsAsciiDigit );

    private static bool IsVariant( string subtag ) => subtag.Length >= 5 || subtag.Length == 4 && char.IsAsciiDigit( subtag[ 0 ] );

    private static bool IsPrivateUseSingleton( string subtag ) => subtag.Equals( PrivateUsePrefix, StringComparison.OrdinalIgnoreCase );

    private static bool IsExtensionSingleton( string subtag ) => subtag.Length == 1 && !IsPrivateUseSingleton( subtag );

    private static bool IsExtensionSubtag( string subtag ) => subtag.Length >= 2;

    private static string Lower( string subtag ) => subtag.ToLowerInvariant();

    private static string Upper( string subtag ) => subtag.ToUpperInvariant();

    private static string TitleCase( string subtag ) => char.ToUpperInvariant( subtag[ 0 ] ) + subtag[ 1 .. ].ToLowerInvariant();

    private static bool AsciiLetter( char value ) => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    private static bool AsciiAlphanumeric( char value ) => AsciiLetter( value ) || char.IsAsciiDigit( value );

    private static InvalidDataException Invalid() => new( SourceModelErrors.InvalidLanguageTag );
}
