using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App.Shell.Ribbon;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.References;

internal static class ReferencesRibbon
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new RibbonPage( StudioRibbonTab.References, 50, () => UiText.RibbonReferences ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "notes",
            10,
            () => new( UiText.RibbonNotes,
                0,
                new RibbonButton( "insert-footnote", UiText.Footnote, "footnote", RibbonCommandSize.Large ),
                new RibbonButton( "insert-endnote", UiText.RibbonEndnote, "document", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonRow( new RibbonButton( "next-note", UiText.RibbonNextNote, "next", RibbonCommandSize.Small ), new RibbonButton( "previous-note", UiText.RibbonPreviousNote, "previous", RibbonCommandSize.Icon ) ),
                    new RibbonButton( "show-notes", UiText.RibbonShowNotes, "list", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "citations",
            20,
            () => new( UiText.RibbonCitations,
                1,
                new RibbonButton( "add-citation", UiText.RibbonAddCitation, "quote", RibbonCommandSize.Large ),
                new RibbonButton( "citation-library", UiText.RibbonZoteroLibrary, "book", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "edit-citation", UiText.RibbonEditCitation, "edit", RibbonCommandSize.Small ), new RibbonButton( "link-citation", UiText.RibbonLinkExistingCitation, "link", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "bibliography",
            30,
            () => new( UiText.RibbonBibliography,
                2,
                new RibbonButton( "insert-bibliography", UiText.RibbonBibliography, "report", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "citation-style", UiText.RibbonCitationStyle, "stylesheet", RibbonCommandSize.Small ),
                    new RibbonRow( new RibbonButton( "refresh-citations", UiText.RibbonRefreshCitations, "refresh", RibbonCommandSize.Small ), new RibbonButton( "bibliography-settings", UiText.RibbonBibliographySettings, "settings", RibbonCommandSize.Icon ) ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "navigation",
            40,
            () => new( UiText.RibbonNavigation,
                1,
                new RibbonButton( "generate-toc", UiText.Contents, "outline", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "toc", UiText.RibbonTocEntry, "bookmark", RibbonCommandSize.Small ), new RibbonButton( "insert-cross-reference", UiText.RibbonCrossReference, "link", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "captions-and-index",
            50,
            () => new( UiText.RibbonCaptionsAndIndex,
                3,
                new RibbonColumn( new RibbonButton( "insert-caption", UiText.TableCaption, "comment", RibbonCommandSize.Small ), new RibbonButton( "list-of-figures", UiText.RibbonListOfFigures, "list", RibbonCommandSize.Small ) ),
                new RibbonColumn( new RibbonButton( "insert-index-entry", UiText.RibbonMarkIndexEntry, "page-anchor", RibbonCommandSize.Small ), new RibbonButton( "insert-index", UiText.RibbonInsertIndex, "book", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "zotero",
            60,
            () => new( UiText.RibbonZotero,
                4,
                new RibbonColumn( new RibbonButton( "zotero-connect", UiText.RibbonConnectZotero, "sync", RibbonCommandSize.Small ), new RibbonButton( "unlink-citations", UiText.RibbonUnlinkCitations, "unlink", RibbonCommandSize.Small ) ),
                new RibbonColumn( new RibbonButton( "zotero-web-connect", UiText.RibbonConnectZoteroWeb, "globe", RibbonCommandSize.Small ),
                    new RibbonRow( new RibbonButton( "zotero-web-refresh", UiText.RibbonRefreshZoteroWeb, "refresh", RibbonCommandSize.Icon ), new RibbonButton( "zotero-web-disconnect", UiText.RibbonDisconnectZoteroWeb, "close", RibbonCommandSize.Icon ) ) ) ) );
    }
}
