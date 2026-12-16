using Vipl.BookProof.Core;

namespace Vipl.BookProof.Ribbon.Pages;

public enum ViewRibbonField
{
    Appearance, PanelToggles
}

public static class ViewRibbon
{
    /// <summary>A standalone reader has neither source editors nor comparison, PDF or proofing panels.</summary>
    internal static WorkspaceRibbon Reader( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.View;
        var tools = new RibbonTools( text );
        return new( new( tab, 110, () => text( "View" ) ),
            new RibbonSection( tab, "document", 10, () => tools.Group( "Document", 0,
                tools.Pair( ( "focus-find", "FindInEPUB", "search" ), ( "reading-fit-width", "FitWidth", "fit-width" ) ) ) ),
            new RibbonSection( tab, "appearance", 20, () => Appearance( tools ) ),
            new RibbonSection( tab,
                "display",
                30,
                () => tools.Group( "RibbonDisplay", 2,
                    new RibbonColumn( new RibbonCheckBox( "toggle-page-markers", text( "RibbonPageMarkers" ) ),
                        tools.Small( "document-view-preferences", "DocumentViewPreferences", "settings" ) ) ) ),
            new RibbonSection( tab,
                "panels",
                40,
                () => tools.Group( "Panels", 0,
                    tools.Pair( ( "toggle-panel:bookmarks", "RibbonBookmarks", "bookmark" ), ( "panel-annotations", "RibbonAnnotations", "list" ) ),
                    tools.Small( "toggle-panel:history", "History", "history" ) ) ) );
    }

    private static RibbonGroupContent Appearance( RibbonTools tools ) => tools.Group( "Appearance", 1,
        new RibbonColumn( new RibbonControl<ViewRibbonField>( ViewRibbonField.Appearance ), new RibbonField( RibbonFieldKind.ReadingGallery ) ) );

    public static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.View;
        var tools = new RibbonTools( text );
        return new( new( tab, 110, () => text( "View" ) ),
            new RibbonSection( tab, "document", 10, Document ),
            new RibbonSection( tab, "appearance", 20, () => Appearance( tools ) ),
            new RibbonSection( tab, "display", 30, Display ),
            new RibbonSection( tab, "panels", 40, Panels ) );

        RibbonGroupContent Document() => tools.Group( "Document",
            0,
            // The second row shows the active pane's view and page presentation as icons; each pane header has its own modes.
            new RibbonColumn( new RibbonRow( tools.Small( "focus-find", "FindInEPUB", "search" ), tools.Small( "mode-compare", "RibbonStartComparison", "compare" ) ),
                new RibbonRow( tools.Icon( "view-design", "RibbonReading", "book" ),
                    tools.Icon( "view-split", "Split", "split" ),
                    tools.Icon( "view-code", "Html", "code" ),
                    tools.Icon( "reading-fit-width", "FitWidth", "fit-width" ),
                    Presentation() ) ) );

        RibbonGroupContent Display() => tools.Group( "RibbonDisplay",
            1,
            new RibbonColumn( new RibbonCheckBox( "toggle-page-markers", text( "RibbonPageMarkers" ) ), new RibbonCheckBox( "show-blocks", text( "RibbonBlockBoundaries" ) ) ),
            new RibbonColumn( new RibbonCheckBox( "formatting-marks", text( "FormattingMarks" ) ), new RibbonCheckBox( "whitespace", text( "Whitespace" ) ) ),
            new RibbonColumn( new RibbonCheckBox( "show-formatting", text( "RibbonDirectFormatting" ) ), new RibbonCheckBox( "show-ocr-diffs", text( "RibbonOcrDifferences" ) ) ),
            new RibbonColumn( new RibbonRow( tools.Icon( "source-page-previous", "PreviousSourcePage", "previous" ), tools.Icon( "source-page-next", "NextSourcePage", "next" ) ),
                tools.Small( "source-page-go", "GoToSourcePage", "page-anchor" ) ) );

        RibbonGroupContent Panels()
        {
            // The menu mirrors the two icon rows. Search and Source have shorter menu labels.
            RibbonButton[] panels = [
                tools.Icon( "toggle-panel:book", "Contents", "tree" ),
                tools.Icon( "toggle-panel:styles", "Styles", "layers" ),
                tools.Icon( "toggle-panel:issues", "RibbonIssues", "warning" ),
                tools.Icon( "toggle-panel:bookmarks", "RibbonBookmarks", "bookmark" ),
                tools.Icon( "toggle-panel:find", "RibbonSearchPanel", "search" ),
                tools.Icon( "toggle-panel:source", "RibbonSourceEditor", "code" ),
                tools.Icon( "toggle-panel:dictionaries", "RibbonDictionaries", "dictionary" ),
                tools.Icon( "toggle-panel:history", "History", "history" ) ];
            const int columns = 4;
            return tools.Group( "Panels",
                0,
                new RibbonColumn( new RibbonRow( [ .. panels.Take( columns ) ] ), new RibbonRow( [ .. panels.Skip( columns ) ] ) ),
                new RibbonChoiceMenu( text( "RibbonMorePanels" ),
                    "panels",
                    [ .. panels.Select( panel => ( MenuLabel( panel ), panel.Id ) ),
                        ( text( "DockFloatPinOrHideWorkspaceTools" ), "tool-docking" ),
                        ( text( "AutomaticPanelLayout" ), "auto-panels" ),
                        ( text( "ResizeSourceColumns" ), "focus-source-divider" ),
                        ( text( "BalanceSourceColumns" ), "balance-source-columns" ) ] ),
                new RibbonControl<ViewRibbonField>( ViewRibbonField.PanelToggles ) );

            string MenuLabel( RibbonButton panel ) => panel.Id switch
            {
                "toggle-panel:find" => text( "RibbonSearch" ),
                "toggle-panel:source" => text( "Source" ),
                _ => panel.Label
            };
        }

        RibbonChoiceMenu Presentation() => new( text( "Presentation" ),
            "eye",
            ( text( "Continuous" ), "continuous" ),
            ( text( "RibbonPaginated" ), "pages" ),
            ( text( "PageBreaksZigzag" ), "page-breaks-zigzag" ),
            ( text( "PageBreaksLine" ), "page-breaks-line" ),
            ( text( "PageBreaksHidden" ), "page-breaks-hidden" ),
            ( text( "CurrentHtml" ), "current-html" ),
            ( text( "EntireEpub" ), "entire-epub" ),
            ( text( "Ruler" ), "ruler" ),
            ( text( "DarkDocumentPaper" ), "paper-theme" ),
            ( text( "CodeAndSplitPreferences" ), "source-view-preferences" ),
            ( text( "DocumentViewPreferences" ), "document-view-preferences" ),
            ( text( "ResetPaperAndZoom" ), "reset-document-view" ),
            ( text( "ContinuousPdfView" ), "pdf-continuous" ),
            ( text( "FitWidth" ), "pdf-fit" ) )
        {
            ShowLabel = false
        };
    }
}
