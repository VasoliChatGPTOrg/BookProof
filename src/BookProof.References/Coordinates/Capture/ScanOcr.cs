using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.References;

/// <summary>
/// A word an OCR engine read on a scanned page, with its box as fractions of the page image (0 at the left and top, 1 at the right and
/// bottom), so the box does not depend on the resolution the page was rendered at: the scan rectangle evidence of an image-only page
/// (#686). Confidence is the engine's word confidence from 0 to 100, or null when it states none.
/// </summary>
public sealed record OcrWord( string Text, double Left, double Top, double Width, double Height, int? Confidence );

/// <summary>The text an OCR engine read on one page, lines separated by line breaks, and its words with their boxes.</summary>
public sealed record OcrPage( string Text, ImmutableArray<OcrWord> Words );

/// <summary>An OCR engine for scanned pages without a text layer (#686). Implementations never guess: a page they cannot read is null.</summary>
public interface IScanOcr
{
    /// <summary>Whether the engine can run here.</summary>
    bool IsAvailable { get; }

    /// <summary>Reads one page image (PNG) in the languages given as Tesseract codes such as <c>deu+lat</c>; null when nothing could be read.</summary>
    Task<OcrPage?> RecognizeAsync( ImmutableArray<byte> image, string languages, CancellationToken ct = default );

    /// <summary>
    /// The language codes the engine has trained data for, or null when it cannot say. Capture names the languages of a request that are
    /// not among them before any page is read; a null answer refuses none beforehand.
    /// </summary>
    Task<ImmutableArray<string>?> InstalledLanguagesAsync( CancellationToken ct = default );
}

/// <summary>
/// What OCR added to a scan's text layer: the completed layer, the page each recognized page holds (null for a page that already had text
/// or could not be read) and the pages OCR could not read.
/// </summary>
public sealed record ScanOcrResult( PdfTextLayer Layer, ImmutableArray<OcrPage?> Recognized, ImmutableArray<int> Unreadable );

/// <summary>
/// The OCR fallback of scan capture (#686, owner decision of 2026-12-18: Tesseract). Only pages with no text of their own are read; a page
/// with a text layer keeps it, since that is what the PDF states. Every page OCR reads is reported, and a page it cannot read stays empty
/// and is listed, so capture never treats an unread page as having no marker.
/// </summary>
public static partial class ScanOcrFallback
{
    /// <summary>Tesseract language codes, each three letters with an optional script or variant suffix, joined by plus signs.</summary>
    [ GeneratedRegex( "^[a-z]{3}(_[a-z]+)?(\\+[a-z]{3}(_[a-z]+)?)*$", RegexOptions.CultureInvariant ) ]
    private static partial Regex LanguageCodes();

    private const char LanguageSeparator = '+';

    /// <summary>Whether <paramref name="languages"/> names Tesseract languages in the accepted form.</summary>
    public static bool IsLanguageList( string languages ) => LanguageCodes().IsMatch( languages );

    /// <summary>Whether <paramref name="language"/> is one Tesseract language code.</summary>
    public static bool IsLanguage( string language ) => !language.Contains( LanguageSeparator ) && IsLanguageList( language );

    /// <summary>
    /// The languages of the list <paramref name="languages"/> that are not among <paramref name="installed"/>, each once and in the
    /// order written. Tesseract reads on in the languages it could load when another of the list has no trained data, so a missing one
    /// would otherwise only show as worse text.
    /// </summary>
    public static ImmutableArray<string> MissingLanguages( string languages, ImmutableArray<string> installed ) =>
    [
        .. languages.Split( LanguageSeparator )
            .Distinct()
            .Where( language => !installed.Contains( language ) )
    ];

    /// <summary>The resolution a scan page is rendered at for OCR: Tesseract reads print best at about 300 dpi.</summary>
    public const int PageImageDpi = 300;

    private const string SerbianCyrillic = "srp", SerbianLatin = "srp_latn", Norwegian = "nor", SimplifiedChinese = "chi_sim", TraditionalChinese = "chi_tra",
        CyrillicSuffix = "_cyrl", LatinScript = "Latn", CyrillicScript = "Cyrl", TraditionalScript = "Hant";

    /// <summary>The regions whose Chinese is written in traditional characters when the tag states no script.</summary>
    private static readonly string[] TraditionalChineseRegions = [ "TW", "HK", "MO" ];

    /// <summary>
    /// The Tesseract languages to offer for a book whose package declares the BCP 47 tag <paramref name="bookLanguage"/>, or an empty
    /// string when the tag names no language. Tesseract's codes are the three-letter ISO 639-2 codes, except where it names a script or
    /// writes Norwegian and Chinese its own way; Serbian without a script is offered in both. This is only the default the dialog shows:
    /// the reader sees it and may change it before any page is read.
    /// </summary>
    public static string LanguagesFor( string? bookLanguage )
    {
        var subtags = ( bookLanguage ?? "" ).Trim().Split( '-', '_' );
        var language = subtags[ 0 ].ToLowerInvariant();
        var code = language switch
        {
            "sr" => Has( LatinScript ) ? SerbianLatin : Has( CyrillicScript ) ? SerbianCyrillic : SerbianCyrillic + LanguageSeparator + SerbianLatin,
            "zh" => Has( TraditionalScript ) || TraditionalChineseRegions.Any( Has ) ? TraditionalChinese : SimplifiedChinese,
            "no" or "nb" or "nn" => Norwegian,
            "az" or "uz" when Has( CyrillicScript ) => ThreeLetterCode( language ) + CyrillicSuffix,
            _ => ThreeLetterCode( language )
        };
        return IsLanguageList( code ) ? code : "";

        bool Has( string subtag ) => subtags.Skip( 1 ).Contains( subtag, StringComparer.OrdinalIgnoreCase );
    }

    /// <summary>The ISO 639-2 code of a primary language subtag: a three-letter subtag is its own code, a two-letter one is looked up.</summary>
    private static string ThreeLetterCode( string language )
    {
        if ( language.Length != 2 || !language.All( char.IsAsciiLetterLower ) )
            return language;

        try
        {
            return CultureInfo.GetCultureInfo( language ).ThreeLetterISOLanguageName;
        }
        catch ( CultureNotFoundException )
        {
            return "";
        }
    }

    /// <summary>
    /// Fills each page of <paramref name="layer"/> that has no text with what <paramref name="ocr"/> reads on the image
    /// <paramref name="pageImage"/> renders for it; a page the renderer or the engine cannot read is listed as unreadable.
    /// </summary>
    public static async Task<ScanOcrResult> CompleteAsync( PdfTextLayer layer, Func<int, CancellationToken, Task<ImmutableArray<byte>?>> pageImage, IScanOcr ocr,
        string languages, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( layer );
        ArgumentNullException.ThrowIfNull( pageImage );
        ArgumentNullException.ThrowIfNull( ocr );
        if ( !IsLanguageList( languages ) )
        {
            throw new ArgumentException( languages, nameof( languages ) );
        }

        var pages = layer.Pages.ToBuilder();
        var recognized = new OcrPage?[ pages.Count ];
        List<int> unreadable = [];
        for ( var index = 0; index < pages.Count; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( !string.IsNullOrWhiteSpace( pages[ index ] ) )
                continue;

            var image = await pageImage( index, ct ).ConfigureAwait( false );
            var page = image is { IsDefaultOrEmpty: false } bytes && ocr.IsAvailable ? await ocr.RecognizeAsync( bytes, languages, ct ).ConfigureAwait( false ) : null;
            if ( page is null || string.IsNullOrWhiteSpace( page.Text ) )
            {
                unreadable.Add( index );
                continue;
            }

            pages[ index ] = page.Text;
            recognized[ index ] = page;
        }

        return new( new( pages.ToImmutable() ), [ .. recognized ], [ .. unreadable ] );
    }
}

/// <summary>
/// Reads Tesseract's hOCR output (an XHTML document whose <c>ocr_page</c>, <c>ocr_line</c> and <c>ocrx_word</c> elements state their
/// <c>bbox</c> in their title) into the page text and its words. External entities and the DTD are never resolved.
/// </summary>
public static partial class HocrReader
{
    private const string PageClass = "ocr_page", LineClass = "ocr_line", WordClass = "ocrx_word", TitleAttribute = "title", ClassAttribute = "class";

    [ GeneratedRegex( @"bbox (\d+) (\d+) (\d+) (\d+)", RegexOptions.CultureInvariant ) ]
    private static partial Regex Box();

    [ GeneratedRegex( "x_wconf (\\d+)", RegexOptions.CultureInvariant ) ]
    private static partial Regex Confidence();

    /// <summary>The page the hOCR document describes, or null when it has no page box or no words.</summary>
    public static OcrPage? Read( string hocr )
    {
        ArgumentNullException.ThrowIfNull( hocr );
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        };
        ( double Width, double Height )? page = null;
        List<List<OcrWord>> lines = [];
        try
        {
            using var reader = XmlReader.Create( new StringReader( hocr ), settings );
            while ( reader.Read() )
            {
                if ( reader.NodeType != XmlNodeType.Element )
                    continue;

                var classes = reader.GetAttribute( ClassAttribute )?.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) ?? [];
                var title = reader.GetAttribute( TitleAttribute ) ?? "";
                if ( classes.Contains( PageClass ) && Bounds( title ) is { } bounds )
                {
                    page = ( bounds.Right, bounds.Bottom );
                }
                else if ( classes.Contains( LineClass ) )
                {
                    lines.Add( [] );
                }
                else if ( classes.Contains( WordClass ) && page is { Width: > 0, Height: > 0 } size && Bounds( title ) is { } box )
                {
                    var text = reader.ReadElementContentAsString().Trim();
                    if ( text.Length == 0 )
                        continue;
                    if ( lines.Count == 0 )
                    {
                        lines.Add( [] );
                    }

                    var confidence = Confidence().Match( title ) is { Success: true } match ? int.Parse( match.Groups[ 1 ].Value, CultureInfo.InvariantCulture ) : ( int? ) null;
                    lines[ ^ 1 ].Add( new( text,
                        box.Left / size.Width,
                        box.Top / size.Height,
                        ( box.Right - box.Left ) / size.Width,
                        ( box.Bottom - box.Top ) / size.Height,
                        confidence ) );
                }
            }
        }
        catch ( XmlException )
        {
            return null;
        }

        var written = lines.Where( line => line.Count > 0 ).ToArray();
        return written.Length == 0
            ? null
            : new OcrPage( string.Join( "\n", written.Select( line => string.Join( " ", line.Select( word => word.Text ) ) ) ),
                [ .. written.SelectMany( line => line ) ] );
    }

    private static ( double Left, double Top, double Right, double Bottom )? Bounds( string title )
    {
        if ( Box().Match( title ) is not { Success: true } match )
            return null;

        return ( Number( 1 ), Number( 2 ), Number( 3 ), Number( 4 ) );

        double Number( int group ) => double.Parse( match.Groups[ group ].Value, CultureInfo.InvariantCulture );
    }
}
