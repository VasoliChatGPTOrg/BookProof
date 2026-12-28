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
        var tools = new RibbonTools( text );
        return Compose( text, tools,
            () => tools.Group( "Document", 0, tools.Pair( ( "focus-find", "FindInEPUB", "search" ), ( "reading-fit-width", "FitWidth", "fit-width" ) ) ),
            Display, Panels );

        RibbonGroupContent Display() => tools.Group( "RibbonDisplay", 2,
            new RibbonColumn( new RibbonCheckBox( "toggle-page-markers", text( "RibbonPageMarkers" ) ),
                tools.Small( "document-view-preferences", "DocumentViewPreferences", "settings" ) ) );

        RibbonGroupContent Panels() => tools.Group( "Panels", 0,
            tools.Pair( ( "toggle-panel:bookmarks", "RibbonBookmarks", "bookmark" ), ( "panel-annotations", "RibbonAnnotations", "list" ) ),
            tools.Small( "toggle-panel:history", "History", "history" ) );
    }

    private static WorkspaceRibbon Compose( Func<string, string> text, RibbonTools tools,
        Func<RibbonGroupContent> document, Func<RibbonGroupContent> display, Func<RibbonGroupContent> panels )
    {
        const StudioRibbonTab tab = StudioRibbonTab.View;
        return new( new( tab, 110, () => text( "View" ) ),
            new RibbonSection( tab, "document", 10, document ),
            new RibbonSection( tab, "panels", 20, panels ),
            new RibbonSection( tab, "display", 30, display ),
            new RibbonSection( tab, "appearance", 40, Appearance ) );

        RibbonGroupContent Appearance() => tools.Group( "Appearance", 1,
            new RibbonColumn( new RibbonControl<ViewRibbonField>( ViewRibbonField.Appearance ), new RibbonField( RibbonFieldKind.ReadingGallery ) ) );
    }

    public static WorkspaceRibbon Create( Func<string, string> text )
    {
        var tools = new RibbonTools( text );
        var view = Compose( text, tools, Document, Display, Panels );
        return view with
        {
            Sections = view.Sections.Add( new( StudioRibbonTab.View, "window", 50, WindowTools ) )
        };

        RibbonGroupContent WindowTools() => tools.Group( "RibbonWindow", 2,
            tools.Pair( ( "tool-docking", "RibbonAllPanels", "dock" ), ( "layout-manage", "RibbonPanelLayouts", "settings" ) ),
            tools.Large( "workspace-customize", "WorkspaceDesignerTitle", "panels" ) );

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
                        ( text( "RibbonResources" ), "focus-book" ),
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
