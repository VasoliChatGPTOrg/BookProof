using System.Collections.Frozen;
using System.Globalization;
using static Vipl.BookProof.Core.CslVocabulary;

namespace Vipl.BookProof.Core;

internal sealed record CslTerm( string Single, string Multiple, string? GenderForm, string? Match );

/// <summary>
/// The terms, date formats and options of one CSL locale. BookProof bundles the unmodified CSL locale files for en-US, sr-Latn-RS
/// and sr-Cyrl-RS (CC BY-SA 3.0, https://citationstyles.org/); a caller may supply another locale file it read.
/// </summary>
public sealed class CslLocale
{
    private const string ResourcePrefix = "BookProof.Csl.locales-";
    /// <summary>The language CSL renders in when neither the text, the book nor the style names one.</summary>
    public const string FallbackLanguage = "en-US";

    /// <summary>The bundled locale files, by their language tag.</summary>
    public static ImmutableArray<string> BundledLanguages { get; } = [ FallbackLanguage, "sr-Cyrl-RS", "sr-Latn-RS" ];

    /// <summary>The bundled locale used for a language tag without a script or region, as the CSL locale repository assigns it.</summary>
    private static readonly FrozenDictionary<string, string> PrimaryDialects = new Dictionary<string, string>
    {
        [ "en" ] = FallbackLanguage,
        [ "sr" ] = "sr-Latn-RS",
        [ "sr-Cyrl" ] = "sr-Cyrl-RS",
        [ "sr-Latn" ] = "sr-Latn-RS"
    }.ToFrozenDictionary( StringComparer.OrdinalIgnoreCase );

    private static readonly FrozenDictionary<string, Lazy<CslLocale>> Bundled = BundledLanguages.ToFrozenDictionary(
        language => language, language => new Lazy<CslLocale>( () => LoadBundled( language ) ), StringComparer.OrdinalIgnoreCase );

    private CslLocale( CslElement locale )
    {
        Language = locale[ "lang" ];
        var terms = new Dictionary<( string Name, string Form ), List<CslTerm>>();
        foreach ( var term in locale.ChildrenNamed( Elements.Terms ).SelectMany( group => group.ChildrenNamed( Elements.Term ) ) )
        {
            if ( term[ "name" ] is not { Length: > 0 } name )
                continue;
            var single = term.Child( Elements.Single )?.Text ?? term.Text;
            var multiple = term.Child( Elements.Multiple )?.Text ?? single;
            var key = ( name, term[ "form" ] ?? "long" );
            if ( !terms.TryGetValue( key, out var variants ) )
            {
                terms[ key ] = variants = [];
            }
            variants.Add( new( single, multiple, term[ "gender-form" ], term[ "match" ] ) );
        }
        TermsByName = terms.ToFrozenDictionary( entry => entry.Key, entry => entry.Value.ToImmutableArray() );
        DateFormats = locale.ChildrenNamed( Elements.Date )
            .Where( date => date[ "form" ] is not null )
            .GroupBy( date => date[ "form" ]!, StringComparer.Ordinal )
            .ToFrozenDictionary( group => group.Key, group => group.First(), StringComparer.Ordinal );
        var options = locale.Child( Elements.StyleOptions );
        PunctuationInQuote = options?[ "punctuation-in-quote" ] is { } quote ? quote == "true" : null;
        LimitDayOrdinalsToDayOne = options?[ "limit-day-ordinals-to-day-1" ] is { } limit ? limit == "true" : null;
        DefinesOrdinals = terms.Keys.Any( key => key.Name.StartsWith( "ordinal", StringComparison.Ordinal ) );
    }

    /// <summary>The language the locale declares, or null for a style locale that applies to every language.</summary>
    public string? Language { get; }

    internal FrozenDictionary<( string Name, string Form ), ImmutableArray<CslTerm>> TermsByName { get; }
    internal FrozenDictionary<string, CslElement> DateFormats { get; }
    internal bool? PunctuationInQuote { get; }
    internal bool? LimitDayOrdinalsToDayOne { get; }
    internal bool DefinesOrdinals { get; }

    public static CslLocale Parse( ReadOnlyMemory<byte> utf8, CancellationToken ct = default ) =>
        Parse( CslXml.Decode( utf8, CslLimits.MaximumLocaleCharacters, LocaleTooLarge, ErrorText.CslLocaleMalformed ), ct );

    public static CslLocale Parse( string xml, CancellationToken ct = default )
    {
        var root = CslXml.Read( xml, Elements.Locale, CslLimits.MaximumLocaleCharacters, LocaleTooLarge, ErrorText.CslLocaleMalformed, ct );
        if ( string.IsNullOrWhiteSpace( root[ "lang" ] ) )
        {
            throw new InvalidDataException( ErrorText.CslLocaleMalformed );
        }
        return new( root );
    }

    internal static CslLocale FromStyle( CslElement locale ) => new( locale );

    /// <summary>
    /// The bundled locale for a language tag: the same tag, or the primary dialect of its language and script. It is null when
    /// no bundled locale has the language; <paramref name="exact"/> tells whether every subtag of the request is in the result.
    /// </summary>
    internal static CslLocale? ForLanguage( string language, out bool exact )
    {
        exact = false;
        var subtags = language.Split( '-' );
        var candidates = new[]
        {
            language, subtags.Length > 1 ? subtags[ 0 ] + "-" + subtags[ 1 ] : "", subtags[ 0 ]
        };
        foreach ( var candidate in candidates.Where( candidate => candidate.Length > 0 ) )
        {
            var tag = Bundled.ContainsKey( candidate ) ? candidate : PrimaryDialects.GetValueOrDefault( candidate );
            if ( tag is null )
                continue;
            var bundledSubtags = tag.Split( '-' );
            exact = subtags.All( subtag => bundledSubtags.Contains( subtag, StringComparer.OrdinalIgnoreCase ) );
            return Bundled[ tag ].Value;
        }
        return null;
    }

    internal static CslLocale Fallback => Bundled[ FallbackLanguage ].Value;

    private static string LocaleTooLarge => ErrorText.Format( ErrorText.CslLocaleTooLarge, CslLimits.MaximumLocaleCharacters );

    private static CslLocale LoadBundled( string language )
    {
        using var stream = typeof( CslLocale ).Assembly.GetManifestResourceStream( ResourcePrefix + language + ".xml" )
            ?? throw new InvalidOperationException( language );
        using var reader = new StreamReader( stream );
        return Parse( reader.ReadToEnd() );
    }
}

/// <summary>
/// The locales a rendering consults, in CSL fallback order: the style's own locale elements for the language, its dialect-free
/// language and every language; the supplied or bundled locale; and the bundled en-US locale.
/// </summary>
internal sealed class CslLocaleChain
{
    private static readonly FrozenDictionary<string, string[]> FormFallbacks = new Dictionary<string, string[]>
    {
        [ "long" ] = [ "long" ],
        [ "short" ] = [ "short", "long" ],
        [ "verb" ] = [ "verb", "long" ],
        [ "verb-short" ] = [ "verb-short", "verb", "long" ],
        [ "symbol" ] = [ "symbol", "short", "long" ]
    }.ToFrozenDictionary( StringComparer.Ordinal );

    private const int LongOrdinalLimit = 10;

    private readonly ImmutableArray<CslLocale> _locales;
    private readonly CslFindingLog _findings;

    private CslLocaleChain( string language, ImmutableArray<CslLocale> locales, CslFindingLog findings )
    {
        Language = language;
        _locales = locales;
        _findings = findings;
        PunctuationInQuote = locales.Select( locale => locale.PunctuationInQuote ).FirstOrDefault( value => value is not null ) ?? false;
        LimitDayOrdinalsToDayOne = locales.Select( locale => locale.LimitDayOrdinalsToDayOne ).FirstOrDefault( value => value is not null ) ?? false;
    }

    /// <summary>The language of the rendering, which selects the collation and whether title case applies.</summary>
    internal string Language { get; }

    internal bool PunctuationInQuote { get; }
    internal bool LimitDayOrdinalsToDayOne { get; }

    internal static CslLocaleChain Build( CslStyle style, string? requested, CslLocale? supplied, CslFindingLog findings )
    {
        var language = requested ?? style.DefaultLocale ?? CslLocale.BundledLanguages[ 0 ];
        var primary = language.Split( '-' )[ 0 ];
        var inline = style.Locales.Select( CslLocale.FromStyle ).ToArray();
        var locales = new List<CslLocale>();
        locales.AddRange( inline.Where( locale => string.Equals( locale.Language, language, StringComparison.OrdinalIgnoreCase ) ) );
        locales.AddRange( inline.Where( locale => !string.Equals( language, primary, StringComparison.OrdinalIgnoreCase ) &&
            string.Equals( locale.Language, primary, StringComparison.OrdinalIgnoreCase ) ) );
        locales.AddRange( inline.Where( locale => locale.Language is null ) );

        var exact = true;
        var bundled = supplied ?? CslLocale.ForLanguage( language, out exact );
        if ( bundled is null || !exact )
        {
            findings.Add( CslFindingKind.LocaleFallback, language + " → " + ( bundled ?? CslLocale.Fallback ).Language );
        }
        if ( bundled is not null )
        {
            locales.Add( bundled );
        }
        if ( bundled != CslLocale.Fallback )
        {
            locales.Add( CslLocale.Fallback );
        }
        return new( bundled?.Language ?? CslLocale.Fallback.Language!, [ .. locales ], findings );
    }

    /// <summary>The term in the requested form or its CSL fallback forms; null, with a finding, when no locale defines it.</summary>
    internal string? Term( string name, string form = "long", bool plural = false )
    {
        foreach ( var candidate in FormFallbacks.GetValueOrDefault( form ) ?? FormFallbacks[ "long" ] )
        {
            foreach ( var locale in _locales )
            {
                if ( locale.TermsByName.TryGetValue( ( name, candidate ), out var variants ) )
                {
                    var term = variants.FirstOrDefault( variant => variant.GenderForm is null ) ?? variants[ 0 ];
                    return plural ? term.Multiple : term.Single;
                }
            }
        }
        _findings.Add( CslFindingKind.MissingTerm, name + " (" + form + ")" );
        return null;
    }

    internal CslElement? DateFormat( string form ) =>
        _locales.Select( locale => locale.DateFormats.GetValueOrDefault( form ) ).FirstOrDefault( date => date is not null );

    /// <summary>
    /// The ordinal suffix of a number by the CSL 1.0.2 rules. The first locale that defines any ordinal term supplies all of them:
    /// a two-digit term matches the last two digits, a one-digit term the last digit, unless its match attribute says otherwise.
    /// </summary>
    internal string Ordinal( int number )
    {
        var locale = _locales.FirstOrDefault( candidate => candidate.DefinesOrdinals ) ?? CslLocale.Fallback;
        var lastTwo = number % 100;
        var lastDigit = number % 10;
        if ( lastTwo >= 10 && OrdinalTerm( locale, lastTwo, number, lastTwo, "last-two-digits" ) is { } twoDigits )
            return twoDigits;
        if ( OrdinalTerm( locale, lastDigit, number, lastTwo, "last-digit" ) is { } oneDigit )
            return oneDigit;
        return locale.TermsByName.TryGetValue( ( "ordinal", "long" ), out var general ) ? general[ 0 ].Single : "";
    }

    internal string LongOrdinal( int number )
    {
        if ( number is >= 1 and <= LongOrdinalLimit )
        {
            var name = "long-ordinal-" + number.ToString( "00", CultureInfo.InvariantCulture );
            foreach ( var locale in _locales )
            {
                if ( locale.TermsByName.TryGetValue( ( name, "long" ), out var variants ) )
                    return variants[ 0 ].Single;
            }
        }
        return number.ToString( CultureInfo.InvariantCulture ) + Ordinal( number );
    }

    private static string? OrdinalTerm( CslLocale locale, int termNumber, int number, int lastTwo, string defaultMatch )
    {
        var name = "ordinal-" + termNumber.ToString( "00", CultureInfo.InvariantCulture );
        if ( !locale.TermsByName.TryGetValue( ( name, "long" ), out var variants ) )
            return null;
        var term = variants.FirstOrDefault( variant => variant.GenderForm is null ) ?? variants[ 0 ];
        var matches = ( term.Match ?? defaultMatch ) switch
        {
            "whole-number" => number == termNumber,
            "last-two-digits" => lastTwo == termNumber,
            _ => number % 10 == termNumber
        };
        return matches ? term.Single : null;
    }
}
