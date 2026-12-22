namespace Vipl.BookProof.App.References;

/// <summary>Stable command identities also explain unavailable tools in saved workspaces of smaller editions.</summary>
internal static class ReferenceCommands
{
#if BOOKPROOF_REFERENCES
    private static string? MissingReason => null;
#else
    private static string MissingReason => UiText.ReferencesNotIncluded;
#endif

#if BOOKPROOF_ZOTERO
    private static string? ZoteroMissingReason => null;
#else
    private static string ZoteroMissingReason => MissingReason ?? UiText.ZoteroNotIncluded;
#endif

    internal static IEnumerable<CommandDefinition> Definitions =>
    [
        new( "import-references", UiText.ImportBibliographicLibrary, RibbonText.RibbonReferences, Icon: "open", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "add-citation", RibbonText.RibbonAddCitation, RibbonText.RibbonReferences, Icon: "quote", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "link-citation", RibbonText.RibbonLinkExistingCitation, RibbonText.RibbonReferences, Icon: "link", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "unlink-citations", RibbonText.RibbonUnlinkCitations, RibbonText.RibbonReferences, Icon: "unlink", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "edit-citation", RibbonText.RibbonEditCitation, RibbonText.RibbonReferences, Icon: "edit", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "citation-library", RibbonText.RibbonZoteroLibrary, RibbonText.RibbonReferences, Icon: "book", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-update-records", UiText.ZoteroUpdateRecordsTitle, RibbonText.RibbonReferences, Icon: "download", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-connect", UiText.ZoteroConnectionTitle, RibbonText.RibbonReferences, Icon: "sync", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "citation-style", RibbonText.RibbonCitationStyle, RibbonText.RibbonReferences, Icon: "stylesheet", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "insert-bibliography", RibbonText.RibbonBibliography, RibbonText.RibbonReferences, Icon: "report", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "bibliography-settings", RibbonText.RibbonBibliographySettings, RibbonText.RibbonReferences, Icon: "settings", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "refresh-citations", UiText.RefreshCitationsTitle, RibbonText.RibbonReferences, Icon: "refresh", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "reference-usage", UiText.ReferenceUsageCommandTitle, RibbonText.RibbonReferences, Icon: "book", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "source-coordinates", UiText.SourceCoordinatesTitle, RibbonText.RibbonReferences, Icon: "page-anchor", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "reference-locators", UiText.ReferenceLocatorsTitle, RibbonText.RibbonReferences, Icon: "search", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "compare-editions", UiText.EditionComparisonTitle, RibbonText.RibbonReferences, Icon: "compare", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-connect", UiText.ZoteroWebConnectionTitle, RibbonText.RibbonReferences, Icon: "globe", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-refresh", RibbonText.RibbonRefreshZoteroWeb, RibbonText.RibbonReferences, Icon: "refresh", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-disconnect", RibbonText.RibbonDisconnectZoteroWeb, RibbonText.RibbonReferences, Icon: "close", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true )
    ];
}
