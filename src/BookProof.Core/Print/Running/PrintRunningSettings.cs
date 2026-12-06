namespace Vipl.BookProof.Core;

/// <summary>
/// The running matter settings of a print profile (#459), named after their settings.
/// <list type="bullet">
/// <item><c>header</c> and <c>footer</c> choose a template: <c>none</c> is empty, <c>book-title</c> is
/// <c>{title}</c>, <c>chapter-title</c> is <c>{section}</c>, <c>page-number</c> is <c>{page}</c>, and <c>custom</c> is the
/// text of <c>headerText</c> or <c>footerText</c>.</item>
/// <item><c>skipNumber</c> is the count of leading pages outside the numbering: they carry no number and no running
/// matter, unless <c>frontRoman</c> numbers them i, ii, iii and so on. <c>numberStart</c> is the number of the first
/// page after them.</item>
/// <item><c>headerOffset</c> and <c>footerOffset</c> are the distances between the text area and the header above it or
/// the footer below it.</item>
/// <item><c>pageMap</c> has no defined form yet; <see cref="PageMapNotApplied"/> reports a profile that states one.</item>
/// </list>
/// </summary>
public sealed record PrintRunningSettings( string HeaderTemplate, string FooterTemplate, int NumberStart, int UnnumberedPages, bool RomanFrontMatter, double HeaderOffsetPoints,
    double FooterOffsetPoints, bool PageMapNotApplied )
{
    private const string HeaderKey = "header", FooterKey = "footer", HeaderTextKey = "headerText", FooterTextKey = "footerText", NumberStartKey = "numberStart", SkipKey = "skipNumber",
        RomanKey = "frontRoman", PageMapKey = "pageMap", HeaderOffsetKey = "headerOffset", FooterOffsetKey = "footerOffset";

    private const string None = "none", Custom = "custom", ChapterTitle = "chapter-title", BookTitle = "book-title";
    private const double PointsPerMillimeter = 72 / 25.4;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ HeaderKey, FooterKey, HeaderTextKey, FooterTextKey, NumberStartKey, SkipKey, RomanKey, PageMapKey, HeaderOffsetKey, FooterOffsetKey ];

    /// <summary>The settings among <see cref="SettingKeys"/> that are read only to report that the print does not apply them.</summary>
    public static ImmutableArray<string> UnappliedKeys { get; } = [ PageMapKey ];

    /// <summary>Whether any page can carry a header or a footer.</summary>
    public bool HasRunningText => HeaderTemplate.Length > 0 || FooterTemplate.Length > 0;

    /// <summary>Whether a template names the section of a page, which only the contents of the output give.</summary>
    public bool UsesSections => ( HeaderTemplate + FooterTemplate ).Contains( PrintRunningMatter.SectionToken, StringComparison.Ordinal );

    /// <summary>Whether the pages are numbered otherwise than from one on the first page.</summary>
    public bool NumbersDifferFromPages => NumberStart != 1 || UnnumberedPages > 0;

    public static PrintRunningSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var header = Text( HeaderKey ) switch
        {
            None => "",
            Custom => Text( HeaderTextKey ),
            ChapterTitle => PrintRunningMatter.SectionToken,
            BookTitle => PrintRunningMatter.TitleToken,
            _ => ""
        };
        var footer = Text( FooterKey ) switch
        {
            None => "",
            Custom => Text( FooterTextKey ),
            _ => PrintRunningMatter.PageToken
        };
        return new( header,
            footer,
            ( int ) PrintProfiles.Value( profile, NumberStartKey ).Number,
            ( int ) PrintProfiles.Value( profile, SkipKey ).Number,
            PrintProfiles.Value( profile, RomanKey ).Flag,
            Points( HeaderOffsetKey ),
            Points( FooterOffsetKey ),
            Text( PageMapKey ).Length > 0 );

        string Text( string key ) => PrintProfiles.Value( profile, key ).Text.Trim();

        double Points( string key ) => ( double ) PrintProfiles.Value( profile, key ).Number * PointsPerMillimeter;
    }
}
