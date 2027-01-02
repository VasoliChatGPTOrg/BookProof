namespace Vipl.BookProof.Ribbon;

/// <summary>The shared page keeps notes, navigation and captions available even in editions without citation tools.</summary>
public static class ReferencesRibbon
{
    public static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.References;
        var tools = new RibbonTools( text );
        return new( new( tab, 50, () => text( "RibbonReferences" ) ),
            new RibbonSection( tab, "notes", 10, Notes ),
            new RibbonSection( tab, "citations", 20, Citations ),
            new RibbonSection( tab, "bibliography", 30, Bibliography ),
            new RibbonSection( tab, "zotero", 40, Zotero ),
            new RibbonSection( tab, "navigation", 50, Navigation ),
            new RibbonSection( tab, "captions-and-index", 60, CaptionsAndIndex ) );

        RibbonGroupContent Notes() => tools.Group( "RibbonNotes",
            0,
            tools.Large( "insert-footnote", "Footnote", "footnote" ),
            tools.Large( "insert-endnote", "RibbonEndnote", "document" ),
            new RibbonColumn( new RibbonRow( tools.Small( "next-note", "RibbonNextNote", "next" ), tools.Icon( "previous-note", "RibbonPreviousNote", "previous" ) ),
                tools.Small( "show-notes", "RibbonShowNotes", "list" ) ) );

        RibbonGroupContent Citations() => tools.Group( "RibbonCitations",
            1,
            tools.Large( "add-citation", "RibbonAddCitation", "quote" ),
            tools.Large( "citation-library", "RibbonZoteroLibrary", "book" ),
            tools.Pair( ( "edit-citation", "RibbonEditCitation", "edit" ), ( "link-citation", "RibbonLinkExistingCitation", "link" ) ) );

        RibbonGroupContent Bibliography() => tools.Group( "RibbonBibliography",
            2,
            tools.Large( "insert-bibliography", "RibbonBibliography", "report" ),
            new RibbonColumn( tools.Small( "citation-style", "RibbonCitationStyle", "stylesheet" ),
                new RibbonRow( tools.Small( "refresh-citations", "RibbonRefreshCitations", "refresh" ), tools.Icon( "bibliography-settings", "RibbonBibliographySettings", "settings" ) ) ) );

        RibbonGroupContent Navigation() => tools.Group( "RibbonNavigation", 1,
            tools.Large( "generate-toc", "RibbonGenerateToc", "refresh" ),
            tools.Pair( ( "toc", "RibbonEditToc", "outline" ), ( "insert-cross-reference", "RibbonCrossReference", "link" ) ) );

        RibbonGroupContent CaptionsAndIndex() => tools.Group( "RibbonCaptionsAndIndex",
            3,
            tools.Pair( ( "insert-caption", "TableCaption", "comment" ), ( "list-of-figures", "RibbonListOfFigures", "list" ) ),
            tools.Pair( ( "insert-index-entry", "RibbonMarkIndexEntry", "page-anchor" ), ( "insert-index", "RibbonInsertIndex", "book" ) ) );

        RibbonGroupContent Zotero() => tools.Group( "RibbonZotero",
            4,
            new RibbonColumn(
                new RibbonRow( tools.Small( "zotero-connect", "RibbonConnectZotero", "sync" ), tools.Icon( "zotero-update-records", "RibbonUpdateZoteroRecords", "download" ) ),
                tools.Small( "unlink-citations", "RibbonUnlinkCitations", "unlink" ) ),
            new RibbonColumn( tools.Small( "zotero-web-connect", "RibbonConnectZoteroWeb", "globe" ),
                new RibbonRow( tools.Icon( "zotero-web-refresh", "RibbonRefreshZoteroWeb", "refresh" ), tools.Icon( "zotero-web-disconnect", "RibbonDisconnectZoteroWeb", "close" ) ) ) );
    }
}
