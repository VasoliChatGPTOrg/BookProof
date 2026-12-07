using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

/// <summary>What a line of the generated title page is, which decides how it is set.</summary>
public enum PrintTitleLineKind
{
    Title, Author, Detail
}

/// <summary>One line of the generated title page.</summary>
public readonly record struct PrintTitleLine( PrintTitleLineKind Kind, string Text );

/// <summary>
/// The front matter of a print output (#457): whether the book's own cover page is printed, and the lines of a generated
/// title page. Both exist only in the output.
/// <list type="bullet">
/// <item><c>coverMode</c> <c>source-existing</c> prints the book as it is. <c>generated-title-page</c> prints a title
/// page with the output title and author in place of the book's cover page. <c>omit</c> leaves the cover page out.</item>
/// <item><c>metaPage</c> adds the publisher, language, ISBN, series and description the output metadata holds to the
/// title page, which then stands after the book's cover page where that is printed. The lines hold values only, so the
/// page needs no words in the language of the application.</item>
/// <item>The cover page is the first document of the book when all it shows is one image.</item>
/// <item>A replacement cover image (<c>coverFile</c>) is not read: a print takes nothing from outside the book, and
/// <see cref="ReplacementCoverNotUsed"/> reports a profile that names one.</item>
/// </list>
/// </summary>
public sealed record PrintFrontMatter( bool OmitsSourceCover, ImmutableArray<PrintTitleLine> TitlePage, bool ReplacementCoverNotUsed )
{
    private const string CoverModeKey = "coverMode", MetadataPageKey = "metaPage", CoverFileKey = "coverFile";
    private const string GeneratedTitlePage = "generated-title-page", Omit = "omit", IsbnLabel = "ISBN ", SeriesSeparator = ", ";

    /// <summary>The elements that show an image: one of them alone makes a cover page.</summary>
    private const string Images = HtmlTags.Image + ", svg image";

    /// <summary>A print with the book as it is and nothing generated.</summary>
    public static PrintFrontMatter None { get; } = new( false, [], false );

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ CoverModeKey, MetadataPageKey, CoverFileKey ];

    /// <summary>The settings among <see cref="SettingKeys"/> that are read only to report that the print does not apply them.</summary>
    public static ImmutableArray<string> UnappliedKeys { get; } = [ CoverFileKey ];

    /// <summary>The front matter of a profile with the metadata of its output.</summary>
    public static PrintFrontMatter Read( PrintProfile profile, PrintOutputMetadata metadata )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( metadata );
        var mode = PrintProfiles.Value( profile, CoverModeKey ).Text;
        var details = PrintProfiles.Value( profile, MetadataPageKey ).Flag;
        var lines = ImmutableArray.CreateBuilder<PrintTitleLine>();
        if ( mode == GeneratedTitlePage || details )
        {
            lines.Add( new( PrintTitleLineKind.Title, metadata.Title ) );
            Add( lines, PrintTitleLineKind.Author, metadata.Author );
        }

        if ( details )
        {
            AddDetails( lines, metadata );
        }

        return new( mode is GeneratedTitlePage or Omit, lines.ToImmutable(), PrintProfiles.Value( profile, CoverFileKey ).Text.Trim().Length > 0 );
    }

    /// <summary>Whether all a document shows is one image and no text, as the cover page of a book does.</summary>
    public static bool IsCoverPage( IDocument document )
    {
        ArgumentNullException.ThrowIfNull( document );
        return document.Body is { } body && string.IsNullOrWhiteSpace( body.TextContent ) && body.QuerySelectorAll( Images ).Length == 1;
    }

    /// <summary>The detail lines of the metadata page, each only when the output states it.</summary>
    private static void AddDetails( ImmutableArray<PrintTitleLine>.Builder lines, PrintOutputMetadata metadata )
    {
        Add( lines, PrintTitleLineKind.Detail, metadata.Publisher );
        Add( lines, PrintTitleLineKind.Detail, metadata.Language );
        Add( lines, PrintTitleLineKind.Detail, metadata.Isbn.Length > 0 ? IsbnLabel + metadata.Isbn : "" );
        Add( lines, PrintTitleLineKind.Detail, metadata.SeriesIndex.Length > 0 && metadata.Series.Length > 0 ? metadata.Series + SeriesSeparator + metadata.SeriesIndex : metadata.Series );
        Add( lines, PrintTitleLineKind.Detail, metadata.Description );
    }

    private static void Add( ImmutableArray<PrintTitleLine>.Builder lines, PrintTitleLineKind kind, string text )
    {
        if ( text.Length > 0 )
        {
            lines.Add( new( kind, text ) );
        }
    }
}
