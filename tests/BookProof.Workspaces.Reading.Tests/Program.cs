using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Reading.Tests;

// #647, #430 and #470 preserve the Reading arrangement and annotation tools (#441).
public sealed class ReadingTests() : WorkspaceTests( new ReadingWorkspaceModule(),
    new( WorkspaceKind.Reading, WorkMode.Edit, StudioRibbonTab.Reading,
        [ StudioRibbonTab.Home, StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ], [], EditingArrangement.Reading ) )
{
    // #647, #441 and #709. Flow precedes Typography in V18, with the same scale and leading fields.
    [ Fact ]
    public void ReadingAndAnnotationsKeepTheirOrderedGroups()
    {
        var pages = Pages();
        Assert.True( pages is [ { Page: { Tab: StudioRibbonTab.Reading, Order: 120 } },
        { Page: { Tab: StudioRibbonTab.Annotations, Order: 130 } } ] );
        Assert.Equal( "RibbonReading", pages[ 0 ].Page.Title() );
        Assert.Equal( "RibbonAnnotations", pages[ 1 ].Page.Title() );
        Ordered( pages[ 0 ], "navigation", "chapters", "flow", "typography", "source-pages" );
        Ordered( pages[ 1 ], "text-marks", "draw", "ink", "margins", "review-marks" );
    }

    // #671 and #441. Standalone Reading omits the dictionary group and retains its fields. #434: the V17 mock-up has the toggle that breaks the columns at source
    // pages in the same group ("Start a new reading column at source markers (column mode).").
    [ Fact ]
    public void PageMarkersAndReadingFieldsKeepTheirPositions()
    {
        var reading = Pages()[ 0 ];
        Assert.True( reading.Sections[ 4 ].Create().Items is [ RibbonColumn
        {
            Items: [ RibbonCheckBox { Id: "toggle-page-markers" }, RibbonRow { Items: [ .., RibbonButton { Id: "reading-break-at-pages", Checkable: true } ] } ]
        } ] );
        Assert.True( reading.Sections[ 3 ].Create().Items is [ RibbonColumn, RibbonColumn
        {
            Items: [ RibbonField { Kind: RibbonFieldKind.ReadingScale }, RibbonField { Kind: RibbonFieldKind.ReadingLeading } ]
        }, RibbonColumn ] );
    }

    // #414 ("direct chapter/section picker, previous/next chapter distinct from previous/next heading and screen, back/forward navigation history"): the V17 mock-up has the
    // picker between the two heading buttons, and the history and the bookmarks in the row below it.
    [ Fact ]
    public void ContentsStandBetweenTheHeadings()
    {
        Assert.True( Pages()[ 0 ].Sections[ 1 ].Create().Items is [ RibbonColumn
        {
            Items: [
                RibbonRow { Items: [ RibbonButton { Id: "read-previous-heading" }, RibbonField { Kind: RibbonFieldKind.ReadingContents }, RibbonButton { Id: "read-next-heading" } ] },
                RibbonRow { Items: [ RibbonButton { Id: "contents-back" }, RibbonButton { Id: "contents-forward" }, RibbonButton { Id: "bookmark-add" }, .. ] } ]
        } ] );
    }

    // #441. All ink tools are toggles and the two margin controls remain paired. #439: the color and the width of the ink stand beside its tools
    // ("Mockup location: Annotations · Draw, color/thickness, eraser, Undo").
    [ Fact ]
    public void AnnotationToolsKeepToggleAndMarginPairs()
    {
        var marks = Pages()[ 1 ];
        // #709. Text swatches belong to text marks, separate from the drawing palette.
        Assert.True( marks.Sections[ 0 ].Create().Items is [ RibbonButton { Id: "annotate-note" }, RibbonColumn, RibbonField { Kind: RibbonFieldKind.AnnotationColors } ] );
        Assert.True( marks.Sections[ 1 ].Create().Items is [ RibbonColumn
        {
            Items: [
                RibbonRow { Items: [ RibbonButton { Id: "ink-pen", Checkable: true }, RibbonButton { Id: "ink-pencil", Checkable: true } ] },
                RibbonRow { Items: [ RibbonButton { Id: "ink-marker", Checkable: true }, RibbonButton { Id: "ink-eraser", Checkable: true } ] } ]
        } ] );
        Assert.True( marks.Sections[ 2 ].Create().Items is [ RibbonColumn
        {
            Items: [ RibbonField { Kind: RibbonFieldKind.InkColors }, RibbonRow { Items: [ RibbonField { Kind: RibbonFieldKind.InkWidth }, RibbonButton { Id: "ink-settings" } ] } ]
        } ] );
        Assert.True( marks.Sections[ 3 ].Create().Items is [ RibbonColumn
        {
            Items: [ RibbonField { Kind: RibbonFieldKind.AnnotationMarginSide }, RibbonField { Kind: RibbonFieldKind.AnnotationMarginWidth } ]
        } ] );
    }

    private WorkspaceRibbon[] Pages()
    {
        using var provider = Compose();
        return [ .. provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( key => key ) ) ];
    }

    private static void Ordered( WorkspaceRibbon ribbon, params string[] ids )
    {
        Assert.All( ribbon.Sections, section => Assert.Equal( ribbon.Page.Tab, section.Tab ) );
        Assert.Equal( ids, ribbon.Sections.OrderBy( section => section.Order ).Select( section => section.Id ) );
    }
}
