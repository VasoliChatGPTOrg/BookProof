namespace Vipl.BookProof.PrintModel;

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
/// <item><c>pageMap</c> is the advanced running matter of <see cref="PrintPageMap"/> (#590): numbering ranges that take the
/// place of the settings above on the pages they cover, header and footer variants and their alignment.</item>
/// </list>
/// <see cref="BoundRight"/> comes from the binding of the page setup and says which edge of a page is its outer one.
/// </summary>
public sealed record PrintRunningSettings( string HeaderTemplate, string FooterTemplate, int NumberStart, int UnnumberedPages, bool RomanFrontMatter, double HeaderOffsetPoints,
    double FooterOffsetPoints, PrintPageMap PageMap, bool BoundRight )
{
    /// <summary>The key of the advanced running matter, whose problems the inspector lists under its field.</summary>
    public const string PageMapKey = "pageMap";

    private const string HeaderKey = "header", FooterKey = "footer", HeaderTextKey = "headerText", FooterTextKey = "footerText", NumberStartKey = "numberStart", SkipKey = "skipNumber",
        RomanKey = "frontRoman", HeaderOffsetKey = "headerOffset", FooterOffsetKey = "footerOffset";

    private const string None = "none", Custom = "custom", ChapterTitle = "chapter-title", BookTitle = "book-title";
    private const double PointsPerMillimeter = 72 / 25.4;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ HeaderKey, FooterKey, HeaderTextKey, FooterTextKey, NumberStartKey, SkipKey, RomanKey, PageMapKey, HeaderOffsetKey, FooterOffsetKey ];

    /// <summary>Whether any page can carry a header or a footer.</summary>
    public bool HasRunningText => Templates.Any( template => template.Length > 0 );

    /// <summary>
    /// Whether the running matter needs the sections of the output, which only its contents give: a template names the
    /// section of a page, or a variant is for the first page or every page of a section.
    /// </summary>
    public bool UsesSections => Templates.Any( template => template.Contains( PrintRunningMatter.SectionToken, StringComparison.Ordinal ) )
        || PageMap.Variants.Any( variant => variant.Selector is PrintRunningSelector.First or PrintRunningSelector.Section );

    /// <summary>Whether the pages are numbered otherwise than from one on the first page.</summary>
    public bool NumbersDifferFromPages => NumberStart != 1 || UnnumberedPages > 0 || PageMap.Numbers;

    /// <summary>Every header and footer template the pages can take: those of the settings and those of the variants.</summary>
    public IEnumerable<string> Templates => [ HeaderTemplate, FooterTemplate, .. PageMap.Variants.Select( variant => variant.Template ) ];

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
            PrintPageMap.Parse( PrintProfiles.Value( profile, PageMapKey ).Text ),
            PrintMargins.BoundRight( profile ) );

        string Text( string key ) => PrintProfiles.Value( profile, key ).Text.Trim();

        double Points( string key ) => ( double ) PrintProfiles.Value( profile, key ).Number * PointsPerMillimeter;
    }
}
