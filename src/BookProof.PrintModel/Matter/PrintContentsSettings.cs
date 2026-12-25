namespace Vipl.BookProof.PrintModel;

/// <summary>What the contents of a print output are made from (<c>tocMode</c>, #458).</summary>
public enum PrintContentsSource
{
    /// <summary>The table of contents of the book's navigation document.</summary>
    ExistingNavigation,

    /// <summary>The headings of the book, <c>h1</c> to <c>h6</c>, by their rank.</summary>
    Headings,

    /// <summary>The elements the level expressions of the profile select.</summary>
    XPathRules
}

/// <summary>Where a print output shows its contents as pages (<c>tocPlacement</c>, #458).</summary>
public enum PrintContentsPlacement
{
    None, Beginning, End
}

/// <summary>
/// The fallback links of the contents (#589): when the generated entries (headings, level expressions or detected
/// chapters, never the book's own navigation or NCX) number fewer than <paramref name="Threshold"/>, the links of the
/// content documents are added behind them, at most <paramref name="MaxLinks"/>; zero in either switches them off.
/// <paramref name="AllowsDuplicateLabels"/> lets a link whose label is already listed be added when it leads elsewhere.
/// </summary>
public sealed record PrintContentsLinks( int Threshold, int MaxLinks, bool AllowsDuplicateLabels )
{
    /// <summary>Whether links are added to contents with the given count of generated entries.</summary>
    public bool AreAddedTo( int generatedEntries ) => MaxLinks > 0 && generatedEntries < Threshold;
}

/// <summary>
/// The contents settings of a print profile (#458), named after their settings: <c>tocMode</c> chooses the source,
/// <c>tocLevel1</c> to <c>tocLevel3</c> are the level expressions of <see cref="PrintContentsSource.XPathRules"/>,
/// <c>tocFilter</c> is a regular expression that leaves out the entries whose label it matches, <c>tocAutoChapters</c>
/// lists the chapter starts <c>chapterXpath</c> detects when the source gives no entry, <c>tocPlacement</c> and
/// <c>tocTitle</c> place and name the printed contents, and <c>pdfOutline</c> writes the entries as the outline of the
/// PDF whether or not the contents are printed. The fallback links of #589 are bounded by <c>tocThreshold</c>, below
/// which count of generated entries the links of the documents are added, and <c>tocMaxLinks</c>, the most links added;
/// <c>tocDuplicate</c> lets a link whose label is already listed be added when it leads to another place.
/// </summary>
public sealed record PrintContentsSettings( PrintContentsSource Source, ImmutableArray<string> LevelXPaths, string Filter, bool ListsDetectedChapters, string ChapterXPath,
    PrintContentsPlacement Placement, string Title, bool PdfOutline )
{
    /// <summary>The setting that names the printed contents.</summary>
    public const string TitleKey = "tocTitle";

    private const string ModeKey = "tocMode", FilterKey = "tocFilter", ChaptersKey = "tocAutoChapters", ChapterXPathKey = "chapterXpath", PlacementKey = "tocPlacement",
        OutlineKey = "pdfOutline", DuplicateKey = "tocDuplicate", MaxLinksKey = "tocMaxLinks", ThresholdKey = "tocThreshold";

    /// <summary>The fallback links of the profile (#589): how few generated entries call for them, how many are added at most, and whether a label may repeat.</summary>
    public PrintContentsLinks Links { get; private init; } = new( 0, 0, false );

    /// <summary>The settings of the level expressions, from level 1.</summary>
    public static ImmutableArray<string> LevelKeys { get; } = [ "tocLevel1", "tocLevel2", "tocLevel3" ];

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ ModeKey, .. LevelKeys, FilterKey, DuplicateKey, ChaptersKey, MaxLinksKey, ThresholdKey, ChapterXPathKey, PlacementKey, TitleKey, OutlineKey ];

    /// <summary>Whether the output shows the contents anywhere, as pages or as the outline of the PDF.</summary>
    public bool IsUsed => PdfOutline || Placement != PrintContentsPlacement.None;

    public static PrintContentsSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var source = Text( ModeKey ) switch
        {
            "generate-from-headings" => PrintContentsSource.Headings,
            "force-xpath-rules" => PrintContentsSource.XPathRules,
            _ => PrintContentsSource.ExistingNavigation
        };
        var placement = Text( PlacementKey ) switch
        {
            "beginning" => PrintContentsPlacement.Beginning,
            "end" => PrintContentsPlacement.End,
            _ => PrintContentsPlacement.None
        };
        return new( source,
            [ .. LevelKeys.Select( Text ) ],
            Text( FilterKey ),
            PrintProfiles.Value( profile, ChaptersKey ).Flag,
            Text( ChapterXPathKey ),
            placement,
            Text( TitleKey ),
            PrintProfiles.Value( profile, OutlineKey ).Flag )
        {
            Links = new( Count( ThresholdKey ), Count( MaxLinksKey ), PrintProfiles.Value( profile, DuplicateKey ).Flag )
        };

        string Text( string key ) => PrintProfiles.Value( profile, key ).Text.Trim();

        int Count( string key ) => ( int ) Math.Clamp( decimal.Truncate( PrintProfiles.Value( profile, key ).Number ), 0, int.MaxValue );
    }
}
