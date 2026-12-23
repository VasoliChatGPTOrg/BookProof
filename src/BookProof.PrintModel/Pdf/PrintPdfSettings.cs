namespace Vipl.BookProof.PrintModel;

/// <summary>The kind of PDF a print writes (<c>pdfFormat</c>, #461, #596).</summary>
public enum PrintPdfFormat
{
    /// <summary>A PDF with no conformance claim.</summary>
    Pdf,

    /// <summary>PDF/A-2b: an archival file that keeps its appearance.</summary>
    PdfA2B,

    /// <summary>PDF/A-2u: PDF/A-2b whose text can also be read back as Unicode.</summary>
    PdfA2U,

    /// <summary>PDF/UA-1 (#596): a tagged file whose structure assistive technology reads; claimed only where the book states a language.</summary>
    PdfUa1
}

/// <summary>How much the diagnostics of a print hold (<c>verbose</c>, #596).</summary>
public enum PrintDiagnosticsDetail
{
    /// <summary>The summary, the settings, the findings, the fonts and the page sizes of the file.</summary>
    Normal,

    /// <summary>Also every page's boxes and every placed image.</summary>
    Detailed,

    /// <summary>Also where each line of text was laid out on its page, from the retained layout stage.</summary>
    Trace
}

/// <summary>
/// What the PDFs of one print say of themselves and how they are written: the document information of the output and the PDF settings of
/// its profile. The sheets imposed from the pages (#688) and a part taken out of either (#418) follow the pages in this, so all of them
/// say the same.
/// </summary>
public sealed record PrintPdfIdentity( PrintOutputMetadata Metadata, PrintPdfSettings Settings );

/// <summary>
/// The PDF settings of a print profile (#461, #596) as this version applies them: the format, whether links are written,
/// whether the page contents are compressed, whether the file is tagged, the resolution and JPEG quality of images drawn
/// smaller than their pixels, whether the stages of the conversion are kept for the diagnostics and how much those hold.
/// <see cref="NotApplied"/> names, by key, each setting the profile states in a way this version cannot do, so that the
/// print reports it instead of claiming it:
/// <c>pdfPretty</c> indents the retained prepared markup, so it takes
/// effect only with <c>debugStages</c>, as the registry states. <c>debugUncompressed</c> switches compression off like <c>pdfCompress</c> does, and <c>pdf-ua-1</c> tags the file like
/// <c>pdfTagged</c> does.
/// </summary>
public sealed record PrintPdfSettings( PrintPdfFormat Format, bool WritesLinks, bool Compresses, ImmutableArray<string> NotApplied )
{
    private const string FormatKey = "pdfFormat", LinksKey = "pdfLinks", TaggedKey = "pdfTagged", CompressKey = "pdfCompress", ImageDpiKey = "pdfImageDpi", ImageQualityKey = "pdfImageQuality",
        PrettyKey = "pdfPretty", DebugLinksKey = "debugLinks", DebugStagesKey = "debugStages", UncompressedKey = "debugUncompressed", VerboseKey = "verbose";

    /// <summary>The settings read here, by key, in the order the diagnostics list them.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
        [ FormatKey, LinksKey, TaggedKey, CompressKey, ImageDpiKey, ImageQualityKey, PrettyKey, DebugLinksKey, DebugStagesKey, UncompressedKey, VerboseKey ];

    /// <summary>The settings among <see cref="SettingKeys"/> that are read only to report that the print does not apply them.</summary>
    public static ImmutableArray<string> UnappliedKeys { get; } = [];

    /// <summary>
    /// The print stylesheet rule of <c>debugLinks</c> (#596): an outline around every link, which is drawn outside its box, so
    /// the marks leave the layout of the pages as it is and show in the preview, which shows the written PDF, and in the file.
    /// </summary>
    public const string LinkMarkStyle = "a[href] { outline: 0.5pt solid #d40000 !important; }";

    /// <summary>Whether the file carries a structure tree: stated by <c>pdfTagged</c>, or needed by PDF/UA-1.</summary>
    public bool Tagged { get; init; }

    /// <summary>
    /// The pixels per inch an image drawn smaller than its pixels is resampled to (<c>pdfImageDpi</c>); zero keeps every
    /// image as the book has it. An image is never enlarged.
    /// </summary>
    public int ImageResolution { get; init; }

    /// <summary>The JPEG quality, from 1 to 100, of an image the resampling writes again as JPEG (<c>pdfImageQuality</c>).</summary>
    public int ImageQuality { get; init; }

    /// <summary>Whether every link is marked with an outline (<c>debugLinks</c>), which <see cref="LinkMarkStyle"/> draws.</summary>
    public bool MarksLinks { get; init; }

    /// <summary>The print stylesheet the settings add to the profile's: <see cref="LinkMarkStyle"/> when links are marked.</summary>
    public string Style => MarksLinks ? LinkMarkStyle : "";

    /// <summary>Whether the prepared markup, the print stylesheet and the layout are kept for the diagnostics (<c>debugStages</c>).</summary>
    public bool RetainsStages { get; init; }

    /// <summary>Whether the retained prepared markup is indented to be read (<c>pdfPretty</c>); only with <see cref="RetainsStages"/>.</summary>
    public bool IndentsStages { get; init; }

    /// <summary>How much the diagnostics of the print hold (<c>verbose</c>).</summary>
    public PrintDiagnosticsDetail Detail { get; init; }

    /// <summary>
    /// Whether the file says that it is read from right to left (#618): the book is bound on its right edge, and a viewer that
    /// shows two pages at once then puts the earlier one on the right.
    /// </summary>
    public bool ReadsRightToLeft { get; init; }

    /// <summary>Whether the file claims a PDF/A level.</summary>
    public bool IsPdfA => Format is PrintPdfFormat.PdfA2B or PrintPdfFormat.PdfA2U;

    /// <summary>The settings among <see cref="SettingKeys"/> the profile states and the print applies, which the preflight names (#596).</summary>
    public static ImmutableArray<string> StatedAndApplied( PrintProfile profile )
    {
        var notApplied = Read( profile ).NotApplied;
        return [ .. SettingKeys.Where( key => PrintProfiles.IsModified( profile, key ) && !notApplied.Contains( key ) ) ];
    }

    public static PrintPdfSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var format = PrintProfiles.Value( profile, FormatKey ).Text switch
        {
            "pdf-a-2b" => PrintPdfFormat.PdfA2B,
            "pdf-a-2u" => PrintPdfFormat.PdfA2U,
            "pdf-ua-1" => PrintPdfFormat.PdfUa1,
            _ => PrintPdfFormat.Pdf
        };
        var retainsStages = On( DebugStagesKey );
        return new( format, On( LinksKey ), On( CompressKey ) && !On( UncompressedKey ), [] )
        {
            MarksLinks = On( DebugLinksKey ),
            Tagged = On( TaggedKey ) || format == PrintPdfFormat.PdfUa1,
            ImageResolution = ( int ) PrintProfiles.Value( profile, ImageDpiKey ).Number,
            ImageQuality = ( int ) PrintProfiles.Value( profile, ImageQualityKey ).Number,
            RetainsStages = retainsStages,
            IndentsStages = retainsStages && On( PrettyKey ),
            ReadsRightToLeft = PrintMargins.BoundRight( profile ),
            Detail = PrintProfiles.Value( profile, VerboseKey ).Text switch
            {
                "detailed" => PrintDiagnosticsDetail.Detailed,
                "trace" => PrintDiagnosticsDetail.Trace,
                _ => PrintDiagnosticsDetail.Normal
            }
        };

        bool On( string key ) => PrintProfiles.Value( profile, key ).Flag;
    }
}
