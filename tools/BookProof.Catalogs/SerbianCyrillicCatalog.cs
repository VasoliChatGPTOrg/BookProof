using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Vipl.BookProof.Typography;

namespace Vipl.BookProof.Catalogs;

/// <summary>
/// Generates the Serbian Cyrillic interface catalogs (sr-Cyrl) from the Serbian Latin ones (sr-Latn) by transliteration, issue #521.
/// Serbian has one spelling in two scripts, so every <c>*.sr-Latn.resx</c> catalog under a source directory yields a checked-in
/// <c>*.sr-Cyrl.resx</c> next to it; the integration suite regenerates them and fails when a checked-in catalog differs, and
/// the tools/BookProof.Catalogs program writes them. Words convert as whole words through <see cref="SerbianScript"/>, so its digraph
/// exceptions (nad|živeti, in|jekcija) decide lj, nj and dž here as well. Composite format items stay exactly as written, and so do
/// the technical tokens a Serbian Cyrillic text writes in Latin letters: acronyms, units, keys, markup and CSS vocabulary, file
/// names, addresses and product names. docs/design/localization.md documents the rules and the reviewed exceptions.
/// </summary>
public static partial class SerbianCyrillicCatalog
{
    /// <summary>The file name ending of a Serbian Latin catalog.</summary>
    private const string LatinSuffix = ".sr-Latn.resx";

    /// <summary>The file name ending of the Serbian Cyrillic catalog generated next to a Latin one.</summary>
    private const string CyrillicSuffix = ".sr-Cyrl.resx";

    /// <summary>How to rewrite the generated catalogs, named in their header and in the Core suite's check; an XML comment cannot hold a double hyphen.</summary>
    public const string RegenerateHint = "run the tools/BookProof.Catalogs program from the repository root.";

    /// <summary>Build output folders, whose copies of a catalog are not sources.</summary>
    private static readonly string[] BuildOutputFolders = [ "bin", "obj" ];

    /// <summary>Acronyms and abbreviations in capitals; mixed-case ones such as MiB and XPath need no entry.</summary>
    private const string KeptAcronyms = "AD ANSI API ASCII BCP CGSB CSL CSS DOM DPI EPUB GB GIF GNOME HH HTML ID INF ISBN ISO JIS JPEG JSON MB META MM NCX NET NFC NFD "
        + "OCR OPF OS PDF PNG RIS RRGGBB SIS SVG TOC UA URI URL UTC UTF WOFF XHTML XML XMP";

    /// <summary>Paper sizes as their standards write them: ARCH A, CAN P4, DL, RA3 and SRA3.</summary>
    private const string KeptPaperSizes = "ARCH CAN DL RA SRA";

    /// <summary>Units of length and resolution, typographic units and date format letters.</summary>
    private const string KeptUnits = "cm dd dpi em in mm ms pc ppi pt px cicero didot";

    /// <summary>Keys, the English setting names of Zotero's interface and the project file fields that the Serbian Latin text quotes.</summary>
    private const string KeptKeysAndCommandNames = "Advanced Allow Alt Ctrl Down End Enter Esc Escape Home Mapping Options Page Profile "
        + "Reviewed Settings Shift Space Tab Up";

    /// <summary>Markup, CSS and EPUB vocabulary, attribute and element names, language subtags, URL schemes and file name parts.</summary>
    private const string KeptMarkupVocabulary = "alt align aria aside at At bib blank bold book bookproofdict bpautomation bpdesign bpprint bprules bpstyles "
        + "bpworkspace center chapter class color com container content counter css Cyrl doc en epub even example first footer h head header "
        + "historical href html id important import inline Inline inside label lang Latn left media metadata nav none note odd outside p package "
        + "page pagebreak remove rename replace role section set sh span spine sr src start strong style supports title toc type unset unwrap url "
        + "weight wrap zip mailto http https tel";

    /// <summary>Product, platform and font family names with their Serbian case forms, and English words of other programs' texts.</summary>
    private const string KeptNames = "Apple applications app Calibre communicate computer Credential Developer English intent Manager "
        + "Monospace name output Sans Secret secret Serif Service settings Tesseract this tool Unicode Zotero Zotera Zoteru Zoterom";

    /// <summary>
    /// Words that stay in Latin letters wherever they stand as a whole word, matched with their case. Words that mix capitals with
    /// small letters (BookProof, macOS, XPath), contain digits (h2, the 8 of UTF-8) or have a letter outside the Serbian alphabet
    /// (body, Windows) stay without being listed.
    /// </summary>
    private static readonly FrozenSet<string> KeptWords = FrozenSet.Create( StringComparer.Ordinal,
        [ .. string.Join( ' ', KeptAcronyms, KeptPaperSizes, KeptUnits, KeptKeysAndCommandNames, KeptMarkupVocabulary, KeptNames ).Split( ' ' ) ] );

    /// <summary>Serbian words written in capitals, which convert; any other word in capitals must be listed here or in <see cref="KeptWords"/>.</summary>
    private static readonly FrozenSet<string> SerbianCapitalWords = FrozenSet.Create( StringComparer.Ordinal,
        [ .. "IZVOR NAPOMENA NAZIV ORIGINALNA ORIGINALNI POSLE PRE REVIDIRANI REVIZIJE SLOVA TEKUĆI VELIKA VREDNOST".Split( ' ' ) ] );

    /// <summary>
    /// Passages whose reading the word rules cannot decide, matched with their case as whole words. Bracketed parts stay in Latin
    /// letters; every other word of the passage converts letter by letter, even one a word rule would keep. Each must still occur in
    /// a catalog, so a passage that changed or disappeared is reported instead of silently no longer applying.
    /// </summary>
    private static readonly ImmutableArray<KeptPhrase> KeptPhrases =
    [
        .. new[]
        {
            // Latin conformance levels, prompt answers, a Roman numeral and page number prefixes.
            "[PDF/A]",
            "[d/N]",
            "Poglavlje [I]",
            "([A], [B])",

            // Paper series and a Chinese standard.
            "serija [A]",
            "serija [B]",
            "serija [C]",
            "[GB/T]",

            // Serbian words that are also element names, values or English words of a quoted syntax.
            "[re:test]-u",
            "oznakama [g] i [i]",
            "elemente [a], [aside], [p] i [span]",
            "[href], [src], [poster] ili [data]",
            "[b/i] u semantičke",
            "[rename to]",
            "[set] NAZIV=VREDNOST",
            "[đ] kao [dj] i [ß] kao [ss]",
            "[1-4 = i, 5 = none, 6- = 1, 200- = A-1]",
            "[Allow other applications on this computer to communicate with Zotero]",
            "[font-weight: bold; remove margin; rename margin-left to margin-inline-start; replace color: red with green]",
            "[h2 · wrap in div · unwrap · remove · set class=note · unset class]",

            // The Serbian letters of the font preview sample, which a mixed-case word would otherwise keep.
            "ČćĐđŠšŽž"
        }.Select( KeptPhrase.Parse )
    ];

    /// <summary>Entries that stay exactly as written: the Latin autonym, so a reader finds Serbian Latin in every interface language.</summary>
    private static readonly FrozenSet<string> KeptEntries = FrozenSet.Create( StringComparer.Ordinal, "SerbianLanguageName" );

    /// <summary>A composite format item, or an escaped brace pair with the template variable between them ({{page}}).</summary>
    [ GeneratedRegex( @"\{\{\w*\}\}|\{\{|\}\}|\{\d+(?:,-?\d+)?(?::[^{}]*)?\}", RegexOptions.CultureInvariant ) ]
    private static partial Regex FormatItem();

    /// <summary>
    /// A run without spaces that is an address, a file or path name, a qualified name or an expression: it holds ://, @, a dot,
    /// colon, equals, plus, underscore, number sign or backslash between letters or digits, or starts with a dot, number sign, at
    /// sign, exclamation or dollar sign (.zip, #id, @page, !important, $1).
    /// </summary>
    [ GeneratedRegex( @"\S*(?:://|@|\w[.:=+_#\\]\w|(?<!\w)[.#@!$]\w)\S*", RegexOptions.CultureInvariant ) ]
    private static partial Regex TechnicalToken();

    /// <summary>A word: letters, combining marks, digits and underscores.</summary>
    [ GeneratedRegex( @"[\p{L}\p{M}\p{Nd}_]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Word();

    /// <summary>A run of letters and combining marks, the unit of a forced conversion.</summary>
    [ GeneratedRegex( @"[\p{L}\p{M}]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Letters();

    /// <summary>A generated Cyrillic catalog and the text its file must hold.</summary>
    public sealed record GeneratedCatalog( string CyrillicPath, string Text );

    /// <summary>
    /// The Cyrillic catalog of every Latin catalog under <paramref name="sourceDirectory"/>, outside build output. Refuses with every
    /// unclassified capital word, undecided digraph and passage that no longer occurs, so a catalog never ships a guessed reading.
    /// </summary>
    public static ImmutableArray<GeneratedCatalog> Generate( string sourceDirectory )
    {
        var review = new CatalogReview();
        ImmutableArray<GeneratedCatalog> catalogs =
        [
            .. Directory.EnumerateFiles( sourceDirectory, "*" + LatinSuffix, SearchOption.AllDirectories )
                .Where( path => !Path.GetRelativePath( sourceDirectory, path ).Split( Path.DirectorySeparatorChar ).Intersect( BuildOutputFolders ).Any() )
                .Order( StringComparer.Ordinal )
                .Select( path => new GeneratedCatalog( path[ .. ^ LatinSuffix.Length ] + CyrillicSuffix, Catalog( File.ReadAllText( path ), Path.GetFileName( path ), review ) ) )
        ];
        review.Problems.UnionWith( KeptPhrases.Where( phrase => !review.UsedPhrases.Contains( phrase ) ).Select( phrase => "Passage occurs in no catalog: " + phrase.Template ) );
        review.ThrowIfAny();
        return catalogs;
    }

    /// <summary>The Cyrillic text of the Latin catalog entry <paramref name="key"/>; refuses a word the rules cannot decide.</summary>
    public static string Transliterate( string key, string latin )
    {
        var review = new CatalogReview();
        var text = new EntryWriter( key, review ).Write( key, latin );
        review.ThrowIfAny();
        return text;
    }

    /// <summary>The generated catalog file of a Latin catalog: its resource headers, then each entry in order with its value converted.</summary>
    private static string Catalog( string latinCatalog, string fileName, CatalogReview review )
    {
        var root = XDocument.Parse( latinCatalog, LoadOptions.PreserveWhitespace ).Root ?? throw new InvalidDataException( fileName + " has no root element." );
        var text = new StringBuilder();
        text.Append( "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" );
        text.Append( CultureInfo.InvariantCulture, $"<!-- Generated from {fileName} by transliteration (#521, docs/design/localization.md). Do not edit: {RegenerateHint} -->\n" );
        text.Append( "<root>\n" );
        foreach ( var element in root.Elements() )
        {
            var name = element.Attribute( "name" )?.Value ?? throw new InvalidDataException( $"{fileName}: an element has no name." );
            var value = element.Element( "value" )?.Value ?? "";
            if ( element.Name.LocalName == "resheader" )
            {
                text.Append( CultureInfo.InvariantCulture, $"  <resheader name=\"{Escape( name )}\">\n    <value>{Escape( value )}</value>\n  </resheader>\n" );
                continue;
            }
            if ( element.Name.LocalName != "data" || element.Attributes().Any( attribute => attribute.Name != "name" && attribute.Name != XNamespace.Xml + "space" )
                || element.Elements().Any( child => child.Name != "value" ) )
            {
                throw new InvalidDataException( $"{fileName}: {name} is not a plain text entry, which the generator cannot carry over." );
            }
            var converted = new EntryWriter( $"{fileName}: {name}", review ).Write( name, value );
            text.Append( CultureInfo.InvariantCulture, $"  <data name=\"{Escape( name )}\" xml:space=\"preserve\">\n    <value>{Escape( converted )}</value>\n  </data>\n" );
        }
        text.Append( "</root>\n" );
        return text.ToString();
    }

    /// <summary>XML text and attribute escaping; a carriage return is written as a character reference so parsing keeps it.</summary>
    private static string Escape( string text ) => text
        .Replace( "&", "&amp;", StringComparison.Ordinal )
        .Replace( "<", "&lt;", StringComparison.Ordinal )
        .Replace( ">", "&gt;", StringComparison.Ordinal )
        .Replace( "\"", "&quot;", StringComparison.Ordinal )
        .Replace( "\r", "&#xD;", StringComparison.Ordinal );

    /// <summary>What a generation run found: the passages it applied and every word or passage it could not decide.</summary>
    private sealed class CatalogReview
    {
        internal HashSet<KeptPhrase> UsedPhrases { get; } = [];

        internal SortedSet<string> Problems { get; } = new( StringComparer.Ordinal );

        internal void ThrowIfAny()
        {
            if ( Problems.Count > 0 )
            {
                throw new InvalidDataException( "The Serbian Cyrillic catalogs cannot be generated; classify these in SerbianCyrillicCatalog or SerbianScript:\n"
                    + string.Join( "\n", Problems ) );
            }
        }
    }

    /// <summary>A passage of <see cref="KeptPhrases"/>: its template, the text it matches and its parts with whether each stays in Latin.</summary>
    private sealed record KeptPhrase( string Template, string Text, ImmutableArray<( string Text, bool Kept )> Parts )
    {
        internal static KeptPhrase Parse( string template )
        {
            var parts = ImmutableArray.CreateBuilder<( string Text, bool Kept )>();
            var position = 0;
            while ( template.IndexOf( '[', position ) is var open and >= 0 )
            {
                var close = template.IndexOf( ']', open );
                parts.Add( ( template[ position .. open ], false ) );
                parts.Add( ( template[ ( open + 1 ) .. close ], true ) );
                position = close + 1;
            }
            parts.Add( ( template[ position .. ], false ) );
            parts.RemoveAll( part => part.Text.Length == 0 );
            return new( template, string.Concat( parts.Select( part => part.Text ) ), parts.ToImmutable() );
        }
    }

    /// <summary>Writes one entry: format items and kept passages as they are, technical tokens in Latin and the remaining words converted.</summary>
    private sealed class EntryWriter( string entry, CatalogReview review )
    {
        private readonly StringBuilder _text = new();

        internal string Write( string key, string latin )
        {
            if ( KeptEntries.Contains( key ) )
                return latin;
            var position = 0;
            foreach ( Match item in FormatItem().Matches( latin ) )
            {
                AppendPassages( latin[ position .. item.Index ] );
                _text.Append( item.Value );
                position = item.Index + item.Length;
            }
            AppendPassages( latin[ position .. ] );
            return _text.ToString();
        }

        private void AppendPassages( string text )
        {
            var position = 0;
            while ( NextPassage( text, position ) is ( var index, { } phrase ) )
            {
                AppendTokens( text[ position .. index ] );
                foreach ( var ( part, kept ) in phrase.Parts )
                {
                    _text.Append( kept ? part : Letters().Replace( part, letters => Converted( letters.Value ) ?? letters.Value ) );
                }
                review.UsedPhrases.Add( phrase );
                position = index + phrase.Text.Length;
            }
            AppendTokens( text[ position .. ] );
        }

        /// <summary>The first passage at or after <paramref name="start"/> that stands as whole words, the longest one where two start together.</summary>
        private static ( int Index, KeptPhrase? Phrase ) NextPassage( string text, int start )
        {
            ( int Index, KeptPhrase? Phrase ) next = ( text.Length, null );
            foreach ( var phrase in KeptPhrases )
            {
                for ( var index = text.IndexOf( phrase.Text, start, StringComparison.Ordinal ); index >= 0; index = text.IndexOf( phrase.Text, index + 1, StringComparison.Ordinal ) )
                {
                    if ( !StandsAlone( text, index, phrase.Text.Length ) )
                        continue;
                    if ( index < next.Index || index == next.Index && phrase.Text.Length > next.Phrase!.Text.Length )
                    {
                        next = ( index, phrase );
                    }
                    break;
                }
            }
            return next;
        }

        private static bool StandsAlone( string text, int index, int length ) =>
            ( index == 0 || !char.IsLetterOrDigit( text[ index - 1 ] ) ) && ( index + length == text.Length || !char.IsLetterOrDigit( text[ index + length ] ) );

        private void AppendTokens( string text )
        {
            var position = 0;
            foreach ( Match token in TechnicalToken().Matches( text ) )
            {
                AppendWords( text[ position .. token.Index ] );
                _text.Append( token.Value );
                position = token.Index + token.Length;
            }
            AppendWords( text[ position .. ] );
        }

        private void AppendWords( string text ) => _text.Append( Word().Replace( text, word => WordText( word.Value ) ) );

        /// <summary>
        /// A word in Cyrillic, or as written when it has a digit or underscore, is a kept word, mixes capitals with small letters or
        /// has a letter outside the Serbian alphabet. A word in capitals converts only when it is a listed Serbian word.
        /// </summary>
        private string WordText( string word )
        {
            if ( word.Any( character => char.IsDigit( character ) || character == '_' ) || KeptWords.Contains( word ) )
                return word;
            var capitals = word.Length > 1 && !word.Any( char.IsLower );
            switch ( capitals )
            {
                case true when !SerbianCapitalWords.Contains( word ):
                    review.Problems.Add( $"{entry}: the word in capitals {word} is neither a kept word nor a Serbian capital word." );
                    return word;
                case false when word.Skip( 1 ).Any( char.IsUpper ):
                    return word;
                default:
                    return Converted( word ) ?? word;
            }
        }

        /// <summary>A Latin word in Cyrillic, or null when it is not one; a digraph the exceptions do not decide is reported.</summary>
        private string? Converted( string word )
        {
            var converted = SerbianScript.LatinWordToCyrillic( word, out var ambiguous );
            if ( ambiguous )
            {
                review.Problems.Add( $"{entry}: {word} has an lj, nj or dž after a prefix that no SerbianScript exception decides." );
            }
            return converted;
        }
    }
}
