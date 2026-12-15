using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using MarkerEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.RichContent;

public sealed record MarkerActions( Func<Task> Page, Func<Task> NextPage, Func<Task> ScanPage, Func<Task> ThematicBreak, Func<Task> Anchor );

/// <summary>
/// Page markers, thematic breaks and anchors are written at an editable content position.
/// A marker taken from the scan also needs a loaded PDF, which the host reports.
/// </summary>
public sealed class MarkerCommands( Func<string?> editingUnavailable, Func<bool> hasScan, Func<string, string> text )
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

    public void Register<T>( CommandRegistry<T> router, MarkerActions actions ) where T : ICommandDeclaration
    {
        router.Register( Page, actions.Page, editingUnavailable );
        router.Register( NextPage, actions.NextPage, editingUnavailable );
        router.Register( ScanPage, actions.ScanPage, () => editingUnavailable() ?? ( hasScan() ? null : text( "PageFromPdfRequiresScan" ) ) );
        router.Register( ThematicBreak, actions.ThematicBreak, editingUnavailable );
        router.Register( Anchor, actions.Anchor, editingUnavailable );
    }
}
