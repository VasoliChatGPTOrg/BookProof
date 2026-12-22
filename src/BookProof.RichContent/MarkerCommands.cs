using MarkerEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

/// <summary>The commands of the printed page markers, thematic breaks and anchors in the content.</summary>
public static class MarkerCommands
{
    public const string Page = "insert-page";
    public const string NextPage = "page-auto-increment";
    public const string ScanPage = "page-from-pdf";
    public const string ThematicBreak = "insert-thematic-break";
    public const string Anchor = "insert-anchor";

    public static ImmutableArray<MarkerEntry> Pages { get; } = [
        ( Page, "InsertOrEditPageMarker", "page-anchor" )
    ];

    public static ImmutableArray<MarkerEntry> Breaks { get; } = [
        ( ThematicBreak, "RibbonThematicBreak", "thematic-break" )
    ];

    public static ImmutableArray<MarkerEntry> Targets { get; } = [
        ( Anchor, "RibbonAnchor", "anchor" ),
        ( NextPage, "RibbonAutoIncrementPrintedPage", "bookmark" ),
        ( ScanPage, "RibbonUsePdfPageForMarker", "bookmark" )
    ];
}
