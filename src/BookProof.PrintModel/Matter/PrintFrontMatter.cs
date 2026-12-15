using System.Globalization;
using AngleSharp.Dom;

namespace Vipl.BookProof.PrintModel;

/// <summary>What a line of the generated title page is, which decides how it is set.</summary>
public enum PrintTitleLineKind
{
    Title, Author, Detail
}

/// <summary>
/// One line of the generated title page: its text and, for a detail of the metadata page, the name of the field in the
/// language of the output, or empty where the page prints the value alone (#593).
/// </summary>
public readonly record struct PrintTitleLine( PrintTitleLineKind Kind, string Text, string Label = "" );

/// <summary>Where the cover of a print comes from, as <c>coverMode</c> states it.</summary>
public enum PrintCoverMode
{
    /// <summary>The book's own cover page, or the replacement image where the profile names one (<c>source-existing</c>).</summary>
    Source,

    /// <summary>A generated title page with the output title and author in place of a cover (<c>generated-title-page</c>).</summary>
    GeneratedTitlePage,

    /// <summary>No cover at all (<c>omit</c>).</summary>
    Omit
}

/// <summary>Why the replacement cover image a profile names is not printed.</summary>
public enum PrintReplacementCoverUnused
{
    /// <summary>The cover mode generates a title page instead of a cover.</summary>
    TitlePageGenerated,

    /// <summary>The cover mode leaves the cover out.</summary>
    CoverOmitted,

    /// <summary>The book has its own cover page and the profile prefers it.</summary>
    SourceCoverPreferred
}

/// <summary>What a print does about its cover, once it knows whether the book has a cover page and whether the replacement image could be read.</summary>
public readonly record struct PrintCoverArrangement( bool PrintsSourceCover, bool PrintsReplacement, PrintReplacementCoverUnused? ReplacementUnused );

/// <summary>
/// The front matter of a print output (#457, #593): where its cover comes from and the lines of a generated title page.
/// Both exist only in the output; the book is never changed.
/// <list type="bullet">
/// <item><c>coverMode</c> <c>source-existing</c> prints the book's cover page, or the replacement image <c>coverFile</c>
/// names. With <c>preferSourceCover</c> on, the image is printed only for a book without a cover page; off, it takes the
/// place of the book's cover page. <c>generated-title-page</c> prints a title page with the output title and author in
/// place of any cover; <c>omit</c> prints no cover.</item>
/// <item><c>coverAspect</c> fits the replacement image into the text area with its proportions; off, the image fills the
/// area. The book's own cover page is printed as the book styles it.</item>
/// <item><c>metaPage</c> adds the publisher, language, ISBN, series, publication date and description of the output
/// metadata to the title page. The page stands after the cover, as a printed book's title page follows its cover; without
/// a cover it opens the print. Each detail is labelled in the language of the output where the application has the words
/// for it (English and Serbian Latin), and is printed as a value alone otherwise, so no label is ever in another language
/// than the page.</item>
/// <item>The cover page of a book is its first document when all it shows is one image.</item>
/// </list>
/// </summary>
public sealed record PrintFrontMatter( PrintCoverMode CoverMode, string CoverFile, bool PrefersSourceCover, bool PreservesCoverAspect, ImmutableArray<PrintTitleLine> TitlePage )
{
    public const string CoverModeKey = "coverMode", CoverAspectKey = "coverAspect", PreferSourceCoverKey = "preferSourceCover", CoverFileKey = "coverFile", MetadataPageKey = "metaPage";
    private const string GeneratedTitlePage = "generated-title-page", Omit = "omit", IsbnPrefix = "ISBN ", SeriesSeparator = ", ";

    /// <summary>The language subtag of English and the script subtag of Serbian Latin, the output languages whose labels the application has.</summary>
    private const string English = "en", Serbian = "sr", LatinScript = "latn", SubtagSeparator = "-";

    /// <summary>The culture of the Serbian Latin labels.</summary>
    private static readonly CultureInfo SerbianLatin = CultureInfo.GetCultureInfo( "sr-Latn" );

    /// <summary>The elements that show an image: one of them alone makes a cover page.</summary>
    private const string Images = HtmlTags.Image + ", svg image";

    /// <summary>A print with the book as it is and nothing generated.</summary>
    public static PrintFrontMatter None { get; } = new( PrintCoverMode.Source, "", true, true, [] );

    /// <summary>The language of the output, which the generated title page is written in while the book's documents keep theirs (#593).</summary>
    public string TitlePageLanguage { get; init; } = "";

    /// <summary>The portable cover to use when the profile leaves the local-file path unstated.</summary>
    public PrintProfileCoverAsset? EmbeddedCover { get; private init; }

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ CoverModeKey, CoverAspectKey, PreferSourceCoverKey, CoverFileKey, MetadataPageKey ];

    /// <summary>The front matter of a profile with the metadata of its output.</summary>
    public static PrintFrontMatter Read( PrintProfile profile, PrintOutputMetadata metadata )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( metadata );
        var mode = PrintProfiles.Value( profile, CoverModeKey ).Text switch
        {
            GeneratedTitlePage => PrintCoverMode.GeneratedTitlePage,
            Omit => PrintCoverMode.Omit,
            _ => PrintCoverMode.Source
        };
        var details = PrintProfiles.Value( profile, MetadataPageKey ).Flag;
        var lines = ImmutableArray.CreateBuilder<PrintTitleLine>();
        if ( mode == PrintCoverMode.GeneratedTitlePage || details )
        {
            lines.Add( new( PrintTitleLineKind.Title, metadata.Title ) );
            Add( lines, PrintTitleLineKind.Author, metadata.Author );
        }

        if ( details )
        {
            AddDetails( lines, metadata, LabelCulture( metadata.Language ) );
        }

        return new( mode,
            PrintProfiles.Value( profile, CoverFileKey ).Text.Trim(),
            PrintProfiles.Value( profile, PreferSourceCoverKey ).Flag,
            PrintProfiles.Value( profile, CoverAspectKey ).Flag,
            lines.ToImmutable() )
        {
            TitlePageLanguage = metadata.Language,
            EmbeddedCover = profile.EffectiveEmbeddedCover
        };
    }

    /// <summary>
    /// What the print does about its cover for a book that has a cover page or not, with a replacement image that could
    /// be read or not. A replacement that cannot be read leaves the cover as the book has it; the reason is reported
    /// apart from this arrangement. A mode without a cover does not need the image, which is then reported as unused
    /// whether it could be read or not.
    /// </summary>
    public PrintCoverArrangement Arrange( bool bookHasCoverPage, bool replacementReadable )
    {
        var named = CoverFile.Length > 0 || EmbeddedCover is not null;
        return CoverMode switch
        {
            PrintCoverMode.Omit => new( false, false, named ? PrintReplacementCoverUnused.CoverOmitted : null ),
            PrintCoverMode.GeneratedTitlePage => new( false, false, named ? PrintReplacementCoverUnused.TitlePageGenerated : null ),
            _ when !named || !replacementReadable => new( bookHasCoverPage, false, null ),
            _ when PrefersSourceCover && bookHasCoverPage => new( true, false, PrintReplacementCoverUnused.SourceCoverPreferred ),
            _ => new( false, true, null )
        };
    }

    /// <summary>The localized explanation of why a readable replacement cover is not printed.</summary>
    public static string Message( PrintReplacementCoverUnused reason ) => reason switch
    {
        PrintReplacementCoverUnused.TitlePageGenerated => PrintModelText.PrintReplacementCoverTitlePageGenerated,
        PrintReplacementCoverUnused.CoverOmitted => PrintModelText.PrintReplacementCoverOmitted,
        _ => PrintModelText.PrintReplacementCoverSourcePreferred
    };

    /// <summary>Whether all a document shows is one image and no text, as the cover page of a book does.</summary>
    public static bool IsCoverPage( IDocument document )
    {
        ArgumentNullException.ThrowIfNull( document );
        return document.Body is { } body && string.IsNullOrWhiteSpace( body.TextContent ) && body.QuerySelectorAll( Images ).Length == 1;
    }

    /// <summary>The culture whose labels the metadata page prints for an output language, or null where the application has none in that language.</summary>
    private static CultureInfo? LabelCulture( string language )
    {
        var subtags = language.ToLowerInvariant().Split( SubtagSeparator );
        return subtags[ 0 ] switch
        {
            English => CultureInfo.InvariantCulture,
            Serbian when subtags.Contains( LatinScript ) => SerbianLatin,
            _ => null
        };
    }

    /// <summary>The detail lines of the metadata page, each only when the output states it, labelled in <paramref name="labels"/> where given.</summary>
    private static void AddDetails( ImmutableArray<PrintTitleLine>.Builder lines, PrintOutputMetadata metadata, CultureInfo? labels )
    {
        Detail( metadata.Publisher, nameof( PrintModelText.PrintTitlePagePublisher ) );
        Detail( metadata.Language, nameof( PrintModelText.PrintTitlePageLanguage ) );
        Detail( metadata.Isbn.Length > 0 && labels is null ? IsbnPrefix + metadata.Isbn : metadata.Isbn, nameof( PrintModelText.PrintTitlePageIsbn ) );
        Detail( metadata.SeriesIndex.Length > 0 && metadata.Series.Length > 0 ? metadata.Series + SeriesSeparator + metadata.SeriesIndex : metadata.Series, nameof( PrintModelText.PrintTitlePageSeries ) );
        Detail( metadata.PublicationDate, nameof( PrintModelText.PrintTitlePagePublicationDate ) );
        Detail( metadata.Description, nameof( PrintModelText.PrintTitlePageDescription ) );
        return;

        void Detail( string text, string label )
        {
            if ( text.Length > 0 )
            {
                lines.Add( new( PrintTitleLineKind.Detail, text, labels is null ? "" : PrintModelText.Lookup( label, labels ) ) );
            }
        }
    }

    private static void Add( ImmutableArray<PrintTitleLine>.Builder lines, PrintTitleLineKind kind, string text )
    {
        if ( text.Length > 0 )
        {
            lines.Add( new( kind, text ) );
        }
    }
}
