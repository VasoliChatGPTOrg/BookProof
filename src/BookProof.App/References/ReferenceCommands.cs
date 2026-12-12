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
        new( "import-references", UiText.ImportBibliographicLibrary, UiText.RibbonReferences, Icon: "open", MissingHandlerReason: MissingReason ),
        new( "add-citation", UiText.RibbonAddCitation, UiText.RibbonReferences, Icon: "quote", MissingHandlerReason: MissingReason ),
        new( "link-citation", UiText.RibbonLinkExistingCitation, UiText.RibbonReferences, Icon: "link", MissingHandlerReason: MissingReason ),
        new( "unlink-citations", UiText.RibbonUnlinkCitations, UiText.RibbonReferences, Icon: "unlink", MissingHandlerReason: MissingReason ),
        new( "edit-citation", UiText.RibbonEditCitation, UiText.RibbonReferences, Icon: "edit", MissingHandlerReason: MissingReason ),
        new( "citation-library", UiText.RibbonZoteroLibrary, UiText.RibbonReferences, Icon: "book", MissingHandlerReason: ZoteroMissingReason ),
        new( "zotero-connect", UiText.ZoteroConnectionTitle, UiText.RibbonReferences, Icon: "sync", MissingHandlerReason: ZoteroMissingReason ),
        new( "citation-style", UiText.RibbonCitationStyle, UiText.RibbonReferences, Icon: "stylesheet", MissingHandlerReason: MissingReason ),
        new( "insert-bibliography", UiText.RibbonBibliography, UiText.RibbonReferences, Icon: "report", MissingHandlerReason: MissingReason ),
        new( "bibliography-settings", UiText.RibbonBibliographySettings, UiText.RibbonReferences, Icon: "settings", MissingHandlerReason: MissingReason ),
        new( "refresh-citations", UiText.RefreshCitationsTitle, UiText.RibbonReferences, Icon: "refresh", MissingHandlerReason: MissingReason ),
        new( "reference-usage", UiText.ReferenceUsageCommandTitle, UiText.RibbonReferences, Icon: "book", MissingHandlerReason: MissingReason ),
        new( "source-coordinates", UiText.SourceCoordinatesTitle, UiText.RibbonReferences, Icon: "page-anchor", MissingHandlerReason: MissingReason ),
        new( "reference-locators", UiText.ReferenceLocatorsTitle, UiText.RibbonReferences, Icon: "search", MissingHandlerReason: MissingReason ),
        new( "compare-editions", UiText.EditionComparisonTitle, UiText.RibbonReferences, Icon: "compare", MissingHandlerReason: MissingReason ),
        new( "zotero-web-connect", UiText.ZoteroWebConnectionTitle, UiText.RibbonReferences, Icon: "globe", MissingHandlerReason: ZoteroMissingReason ),
        new( "zotero-web-refresh", UiText.RibbonRefreshZoteroWeb, UiText.RibbonReferences, Icon: "refresh", MissingHandlerReason: ZoteroMissingReason ),
        new( "zotero-web-disconnect", UiText.RibbonDisconnectZoteroWeb, UiText.RibbonReferences, Icon: "close", MissingHandlerReason: ZoteroMissingReason ),
    ];
}
