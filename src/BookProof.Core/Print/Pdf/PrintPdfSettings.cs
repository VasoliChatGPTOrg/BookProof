namespace Vipl.BookProof.Core;

/// <summary>The kind of PDF a print writes (<c>pdfFormat</c>, #461).</summary>
public enum PrintPdfFormat
{
    /// <summary>A PDF with no conformance claim.</summary>
    Pdf,

    /// <summary>PDF/A-2b: an archival file that keeps its appearance.</summary>
    PdfA2B,

    /// <summary>PDF/A-2u: PDF/A-2b whose text can also be read back as Unicode.</summary>
    PdfA2U
}

/// <summary>
/// The PDF settings of a print profile (#461) as this version can apply them: the format, whether links are written and
/// whether the page contents are compressed. <see cref="NotApplied"/> names, by key, each setting the profile states in
/// a way this version cannot do, so that the print reports it instead of claiming it:
/// <list type="bullet">
/// <item><c>pdfFormat</c> <c>pdf-ua-1</c> and <c>pdfTagged</c> need a tagged structure, which the print does not write;
/// the file is then written without that claim.</item>
/// <item><c>pdfImageDpi</c>: images are embedded as the book has them.</item>
/// <item><c>pdfPretty</c>, <c>debugLinks</c>, <c>debugStages</c> and <c>verbose</c> have no output yet.</item>
/// </list>
/// <c>debugUncompressed</c> switches compression off like <c>pdfCompress</c> does.
/// </summary>
public sealed record PrintPdfSettings( PrintPdfFormat Format, bool WritesLinks, bool Compresses, ImmutableArray<string> NotApplied )
{
    private const string FormatKey = "pdfFormat", LinksKey = "pdfLinks", TaggedKey = "pdfTagged", CompressKey = "pdfCompress", ImageDpiKey = "pdfImageDpi", PrettyKey = "pdfPretty",
        DebugLinksKey = "debugLinks", DebugStagesKey = "debugStages", UncompressedKey = "debugUncompressed", VerboseKey = "verbose";

    private const string AccessibleFormat = "pdf-ua-1";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ FormatKey, LinksKey, TaggedKey, CompressKey, ImageDpiKey, PrettyKey, DebugLinksKey, DebugStagesKey, UncompressedKey, VerboseKey ];

    /// <summary>The settings among <see cref="SettingKeys"/> that are read only to report that the print does not apply them.</summary>
    public static ImmutableArray<string> UnappliedKeys { get; } = [ TaggedKey, ImageDpiKey, PrettyKey, DebugLinksKey, DebugStagesKey, VerboseKey ];

    public static PrintPdfSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var stated = PrintProfiles.Value( profile, FormatKey ).Text;
        var format = stated switch
        {
            "pdf-a-2b" => PrintPdfFormat.PdfA2B,
            "pdf-a-2u" => PrintPdfFormat.PdfA2U,
            _ => PrintPdfFormat.Pdf
        };
        string?[] notApplied =
        [
            stated == AccessibleFormat ? FormatKey : null,
            On( TaggedKey ) ? TaggedKey : null,
            PrintProfiles.IsModified( profile, ImageDpiKey ) ? ImageDpiKey : null,
            On( PrettyKey ) ? PrettyKey : null,
            On( DebugLinksKey ) ? DebugLinksKey : null,
            On( DebugStagesKey ) ? DebugStagesKey : null,
            PrintProfiles.IsModified( profile, VerboseKey ) ? VerboseKey : null
        ];
        return new( format, On( LinksKey ), On( CompressKey ) && !On( UncompressedKey ), [ .. notApplied.OfType<string>() ] );

        bool On( string key ) => PrintProfiles.Value( profile, key ).Flag;
    }
}
