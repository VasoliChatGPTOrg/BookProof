using System.Collections.Immutable;

namespace Vipl.BookProof.Preferences;

/// <summary>
/// The interface languages #521 requires, in the order of that issue, whether or not their catalogs exist yet. A language is
/// data: its row here and its catalogs. docs/design/localization.md states the script, orthography and formats each row chose.
/// </summary>
public static class InterfaceLocales
{
    private const string EnglishTag = "en", SerbianTag = "sr", SerbianCyrillicTag = "sr-Cyrl", SerbianLatinTag = "sr-Latn", Montenegro = "ME";
    private const string LatinTag = "la", ClassicalLatinTag = "la-x-classic", VulgarLatinTag = "la-x-vulgar", ItalianTag = "it";

    public static ImmutableArray<InterfaceLocale> All { get; } =
    [
        new( "en", "English", "English", InterfaceScript.Latin, "en-US" ),
        new( "zh-Hans", "简体中文", "Mandarin Chinese (Simplified)", InterfaceScript.SimplifiedChinese, "zh-CN" ),
        new( "hi", "हिन्दी", "Hindi", InterfaceScript.Devanagari, "hi-IN" ),
        new( "es", "Español", "Spanish", InterfaceScript.Latin, "es-ES" ),
        new( "ar", "العربية", "Modern Standard Arabic", InterfaceScript.Arabic, "ar-EG" ),
        new( "fr", "Français", "French", InterfaceScript.Latin, "fr-FR" ),
        new( "bn", "বাংলা", "Bengali", InterfaceScript.Bengali, "bn-BD" ),
        new( "pt", "Português", "Portuguese", InterfaceScript.Latin, "pt-BR" ),
        new( "id", "Bahasa Indonesia", "Indonesian", InterfaceScript.Latin, "id-ID" ),
        new( "ur", "اردو", "Urdu", InterfaceScript.Arabic, "ur-PK" ),
        new( "ru", "Русский", "Russian", InterfaceScript.Cyrillic, "ru-RU" ),
        new( "de", "Deutsch", "German", InterfaceScript.Latin, "de-DE" ),
        new( "ja", "日本語", "Japanese", InterfaceScript.Japanese, "ja-JP" ),
        new( "pcm", "Naijá", "Nigerian Pidgin", InterfaceScript.Latin, "en-NG" ),
        new( "arz", "مصرى", "Egyptian Arabic", InterfaceScript.Arabic, "ar-EG" ),
        new( "mr", "मराठी", "Marathi", InterfaceScript.Devanagari, "mr-IN" ),
        new( "vi", "Tiếng Việt", "Vietnamese", InterfaceScript.Latin, "vi-VN" ),
        new( "te", "తెలుగు", "Telugu", InterfaceScript.Telugu, "te-IN" ),
        new( "sw", "Kiswahili", "Swahili", InterfaceScript.Latin, "sw-TZ" ),
        new( "ha", "Hausa", "Hausa", InterfaceScript.Latin, "ha-NG" ),
        new( "tr", "Türkçe", "Turkish", InterfaceScript.Latin, "tr-TR" ),
        new( "pnb-Arab", "پنجابی", "Western Punjabi (Shahmukhi)", InterfaceScript.Arabic, "ur-PK" ),
        new( "tl", "Tagalog", "Tagalog", InterfaceScript.Latin, "fil-PH" ),
        new( "ta", "தமிழ்", "Tamil", InterfaceScript.Tamil, "ta-IN" ),
        new( "yue-Hant", "粵語", "Cantonese (Yue)", InterfaceScript.TraditionalChinese, "zh-HK" ),
        new( "wuu", "吴语", "Wu Chinese", InterfaceScript.SimplifiedChinese, "zh-CN" ),
        new( "fa", "فارسی", "Iranian Persian", InterfaceScript.Arabic, "fa-IR" ),
        new( "ko", "한국어", "Korean", InterfaceScript.Korean, "ko-KR" ),
        new( "am", "አማርኛ", "Amharic", InterfaceScript.Ethiopic, "am-ET" ),
        new( "th", "ไทย", "Thai", InterfaceScript.Thai, "th-TH" ),
        new( "sr-Cyrl", "Српски (ћирилица)", "Serbian (Cyrillic)", InterfaceScript.Cyrillic, "sr-Cyrl-RS" )
        {
            Culture = "sr-Cyrl-RS"
        },
        new( "sr-Latn", "Srpski (latinica)", "Serbian (Latin)", InterfaceScript.Latin, "sr-Latn-RS" )
        {
            Culture = "sr-Latn-RS"
        },
        new( "el", "Ελληνικά", "Modern Greek", InterfaceScript.Greek, "el-GR" ),
        new( "grc", "Ἀρχαία ἑλληνική", "Ancient Greek", InterfaceScript.Greek, "el-GR" ),
        new( "la-x-classic", "Latina classica", "Classical Latin", InterfaceScript.Latin, "en-GB" )
        {
            Catalog = "la-CLASSIC"
        },
        new( "la-x-eccles", "Latina ecclesiastica", "Ecclesiastical Latin", InterfaceScript.Latin, "en-GB" )
        {
            Catalog = "la-ECCLES"
        },
        new( "la-x-neo", "Latina nova", "Neo-Latin", InterfaceScript.Latin, "en-GB" )
        {
            Catalog = "la-NEOLATIN"
        },
        new( "la-x-vulgar", "Latina vulgaris", "Vulgar Latin", InterfaceScript.Latin, "en-GB" )
        {
            Catalog = "la-VULGAR"
        },
        new( "eo", "Esperanto", "Esperanto", InterfaceScript.Latin, "eo-001" ),
        new( "pi", "Pāli", "Pali", InterfaceScript.Latin, "en-GB" ),
        new( "sa", "संस्कृतम्", "Sanskrit", InterfaceScript.Devanagari, "hi-IN" ),
        new( "jv", "Basa Jawa", "Javanese", InterfaceScript.Latin, "jv-ID" ),
        new( "gu", "ગુજરાતી", "Gujarati", InterfaceScript.Gujarati, "gu-IN" ),
        new( "kn", "ಕನ್ನಡ", "Kannada", InterfaceScript.Kannada, "kn-IN" ),
        new( "pl", "Polski", "Polish", InterfaceScript.Latin, "pl-PL" ),
        new( "uk", "Українська", "Ukrainian", InterfaceScript.Cyrillic, "uk-UA" ),
        new( "nl", "Nederlands", "Dutch", InterfaceScript.Latin, "nl-NL" ),
        new( "cs", "Čeština", "Czech", InterfaceScript.Latin, "cs-CZ" ),
        new( "hu", "Magyar", "Hungarian", InterfaceScript.Latin, "hu-HU" ),
        new( "ro", "Română", "Romanian", InterfaceScript.Latin, "ro-RO" ),
        new( "sv", "Svenska", "Swedish", InterfaceScript.Latin, "sv-SE" ),
        new( "da", "Dansk", "Danish", InterfaceScript.Latin, "da-DK" ),
        new( "nb", "Norsk bokmål", "Norwegian (Bokmål)", InterfaceScript.Latin, "nb-NO" ),
        new( "fi", "Suomi", "Finnish", InterfaceScript.Latin, "fi-FI" ),
        new( "he", "עברית", "Modern Hebrew", InterfaceScript.Hebrew, "he-IL" ),
        new( "hy", "Հայերեն", "Armenian", InterfaceScript.Armenian, "hy-AM" ),
        new( "ka", "ქართული", "Georgian", InterfaceScript.Georgian, "ka-GE" ),
        new( "lzh", "文言", "Classical Chinese", InterfaceScript.TraditionalChinese, "zh-TW" ),
        new( "bo-x-classic", "ཆོས་སྐད", "Classical Tibetan", InterfaceScript.Tibetan, "en-GB" )
        {
            Catalog = "bo-CLASSIC"
        },
        new( "hbo", "עברית מקראית", "Biblical Hebrew", InterfaceScript.Hebrew, "he-IL" ),
        new( "syc", "ܣܘܪܝܝܐ", "Classical Syriac", InterfaceScript.Syriac, "en-GB" ),
        new( "arc", "ארמית", "Imperial Aramaic", InterfaceScript.Hebrew, "en-GB" ),
        new( "cu", "Словѣньскъ ѩзыкъ", "Old Church Slavonic", InterfaceScript.Cyrillic, "en-GB" ),
        new( "cop", "ⲧⲙⲛⲧⲣⲙⲛⲕⲏⲙⲉ", "Coptic", InterfaceScript.Coptic, "en-GB" ),
        new( "akk", "Akkadû", "Akkadian", InterfaceScript.Latin, "en-GB" ),
        new( "sux", "Emegir", "Sumerian", InterfaceScript.Latin, "en-GB" ),
        new( "ae", "Avesta", "Avestan", InterfaceScript.Latin, "en-GB" ),
        new( "pmh", "मरहट्ठी", "Prakrit (Maharashtri)", InterfaceScript.Devanagari, "hi-IN" ),
        new( "io", "Ido", "Ido", InterfaceScript.Latin, "en-GB" ),
        new( "ia", "Interlingua", "Interlingua", InterfaceScript.Latin, "en-GB" ),
        new( "jbo", "lojban", "Lojban", InterfaceScript.Latin, "en-GB" ),
        new( "tok", "toki pona", "Toki Pona", InterfaceScript.Latin, "en-GB" ),
        new( "tlh", "tlhIngan Hol", "Klingon", InterfaceScript.Latin, "en-GB" )
    ];

    public static InterfaceLocale English { get; } = Required( EnglishTag );

    /// <summary>
    /// Italian opens the interface in Vulgar Latin at the owner's request. It is an alias, not a translation: the selector
    /// says so, only Vulgar Latin is saved, and it is listed only together with Vulgar Latin.
    /// </summary>
    public static ImmutableArray<InterfaceAlias> Aliases { get; } = [ new( ItalianTag, "Italiano", "Italian", Required( VulgarLatinTag ) ) ];

    /// <summary>
    /// Names that systems and older settings use for a registered language. Norwegian and Filipino are the macro names of
    /// Bokmål and Tagalog; a Chinese region stands for its script.
    /// </summary>
    private static readonly ImmutableDictionary<string, string> OtherNames = new Dictionary<string, string>
    {
        [ LatinTag ] = ClassicalLatinTag,
        [ "zh" ] = "zh-Hans",
        [ "yue" ] = "yue-Hant",
        [ "pnb" ] = "pnb-Arab",
        [ "pa-Arab" ] = "pnb-Arab",
        [ "no" ] = "nb",
        [ "fil" ] = "tl",
        [ "iw" ] = "he",
        [ "in" ] = "id"
    }.ToImmutableDictionary( StringComparer.OrdinalIgnoreCase );

    /// <summary>The language of a tag that a setting holds, where Italian means its target; null when none is meant.</summary>
    public static InterfaceLocale? Find( string tag ) =>
        Aliases.FirstOrDefault( alias => Names( tag ).Contains( alias.Tag, StringComparer.OrdinalIgnoreCase ) )?.Target ?? ForCulture( tag );

    /// <summary>
    /// The language that a culture name of the operating system states, by the most specific part that names one; null when
    /// none is meant. Nobody chose anything here, so an Italian system is not shown Vulgar Latin.
    /// </summary>
    public static InterfaceLocale? ForCulture( string culture ) => Names( culture ).Select( Named ).FirstOrDefault( locale => locale is not null );

    /// <summary>The name itself, then the name without its last part, down to the language: zh-Hans-CN, zh-Hans, zh.</summary>
    private static IEnumerable<string> Names( string culture )
    {
        for ( var name = culture; name.Length > 0; name = name[ .. Math.Max( name.LastIndexOf( '-' ), 0 ) ] )
        {
            // Traditional Chinese is no registered language, so it must not go on to zh, which is zh-Hans.
            if ( TraditionalChinese.Contains( name ) )
            {
                yield break;
            }

            // Serbian without a script is Cyrillic, and Latin in Montenegro, as the Unicode CLDR states for every system.
            if ( name.Equals( SerbianTag, StringComparison.OrdinalIgnoreCase ) )
            {
                yield return culture.EndsWith( "-" + Montenegro, StringComparison.OrdinalIgnoreCase ) ? SerbianLatinTag : SerbianCyrillicTag;
            }
            yield return name;
        }
    }

    private static readonly ImmutableHashSet<string> TraditionalChinese = ImmutableHashSet.Create( StringComparer.OrdinalIgnoreCase, "zh-TW", "zh-HK", "zh-MO", "zh-Hant" );

    private static InterfaceLocale? Named( string name )
    {
        var tag = OtherNames.GetValueOrDefault( name, name );
        return All.FirstOrDefault( locale => locale.Tag.Equals( tag, StringComparison.OrdinalIgnoreCase ) || locale.Catalog.Equals( tag, StringComparison.OrdinalIgnoreCase ) );
    }

    private static InterfaceLocale Required( string tag ) => All.Single( locale => locale.Tag == tag );
}
