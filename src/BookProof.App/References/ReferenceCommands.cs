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
        new( "import-references", UiText.ImportBibliographicLibrary, UiText.RibbonReferences, Icon: "open", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "add-citation", UiText.RibbonAddCitation, UiText.RibbonReferences, Icon: "quote", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "link-citation", UiText.RibbonLinkExistingCitation, UiText.RibbonReferences, Icon: "link", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "unlink-citations", UiText.RibbonUnlinkCitations, UiText.RibbonReferences, Icon: "unlink", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "edit-citation", UiText.RibbonEditCitation, UiText.RibbonReferences, Icon: "edit", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "citation-library", UiText.RibbonZoteroLibrary, UiText.RibbonReferences, Icon: "book", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-update-records", UiText.ZoteroUpdateRecordsTitle, UiText.RibbonReferences, Icon: "download", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-connect", UiText.ZoteroConnectionTitle, UiText.RibbonReferences, Icon: "sync", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "citation-style", UiText.RibbonCitationStyle, UiText.RibbonReferences, Icon: "stylesheet", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "insert-bibliography", UiText.RibbonBibliography, UiText.RibbonReferences, Icon: "report", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "bibliography-settings", UiText.RibbonBibliographySettings, UiText.RibbonReferences, Icon: "settings", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "refresh-citations", UiText.RefreshCitationsTitle, UiText.RibbonReferences, Icon: "refresh", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "reference-usage", UiText.ReferenceUsageCommandTitle, UiText.RibbonReferences, Icon: "book", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "source-coordinates", UiText.SourceCoordinatesTitle, UiText.RibbonReferences, Icon: "page-anchor", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "reference-locators", UiText.ReferenceLocatorsTitle, UiText.RibbonReferences, Icon: "search", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "compare-editions", UiText.EditionComparisonTitle, UiText.RibbonReferences, Icon: "compare", MissingHandlerReason: MissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-connect", UiText.ZoteroWebConnectionTitle, UiText.RibbonReferences, Icon: "globe", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-refresh", UiText.RibbonRefreshZoteroWeb, UiText.RibbonReferences, Icon: "refresh", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true ),
        new( "zotero-web-disconnect", UiText.RibbonDisconnectZoteroWeb, UiText.RibbonReferences, Icon: "close", MissingHandlerReason: ZoteroMissingReason, RefreshOnContentChange: true )
    ];
}
