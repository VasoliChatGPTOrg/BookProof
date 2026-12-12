using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App.References;

internal static class ReferencesRibbon
{
    internal static void Register( IServiceCollection services )
    {
        services.AddRibbonGroup( StudioRibbonTab.References,
            "notes",
            10,
            buttons =>
            Group( UiText.RibbonNotes,
                0,
                buttons.Large( "insert-footnote", UiText.Footnote, "footnote" ),
                buttons.Large( "insert-endnote", UiText.RibbonEndnote, "document" ),
                Column( Row( buttons.Small( "next-note", UiText.RibbonNextNote, "next" ), buttons.Icon( "previous-note", UiText.RibbonPreviousNote, "previous" ) ),
                    buttons.Small( "show-notes", UiText.RibbonShowNotes, "list" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "citations",
            20,
            buttons =>
            Group( UiText.RibbonCitations,
                1,
                buttons.Large( "add-citation", UiText.RibbonAddCitation, "quote" ),
                buttons.Large( "citation-library", UiText.RibbonZoteroLibrary, "book" ),
                Column( buttons.Small( "edit-citation", UiText.RibbonEditCitation, "edit" ), buttons.Small( "link-citation", UiText.RibbonLinkExistingCitation, "link" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "bibliography",
            30,
            buttons =>
            Group( UiText.RibbonBibliography,
                2,
                buttons.Large( "insert-bibliography", UiText.RibbonBibliography, "report" ),
                Column( buttons.Small( "citation-style", UiText.RibbonCitationStyle, "stylesheet" ),
                    Row( buttons.Small( "refresh-citations", UiText.RibbonRefreshCitations, "refresh" ), buttons.Icon( "bibliography-settings", UiText.RibbonBibliographySettings, "settings" ) ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "navigation",
            40,
            buttons =>
            Group( UiText.RibbonNavigation,
                1,
                buttons.Large( "generate-toc", UiText.Contents, "outline" ),
                Column( buttons.Small( "toc", UiText.RibbonTocEntry, "bookmark" ), buttons.Small( "insert-cross-reference", UiText.RibbonCrossReference, "link" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "captions-and-index",
            50,
            buttons =>
            Group( UiText.RibbonCaptionsAndIndex,
                3,
                Column( buttons.Small( "insert-caption", UiText.TableCaption, "comment" ), buttons.Small( "list-of-figures", UiText.RibbonListOfFigures, "list" ) ),
                Column( buttons.Small( "insert-index-entry", UiText.RibbonMarkIndexEntry, "page-anchor" ), buttons.Small( "insert-index", UiText.RibbonInsertIndex, "book" ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.References,
            "zotero",
            60,
            buttons =>
            Group( UiText.RibbonZotero,
                4,
                Column( buttons.Small( "zotero-connect", UiText.RibbonConnectZotero, "sync" ), buttons.Small( "unlink-citations", UiText.RibbonUnlinkCitations, "unlink" ) ),
                Column( buttons.Small( "zotero-web-connect", UiText.RibbonConnectZoteroWeb, "globe" ),
                    Row( buttons.Icon( "zotero-web-refresh", UiText.RibbonRefreshZoteroWeb, "refresh" ), buttons.Icon( "zotero-web-disconnect", UiText.RibbonDisconnectZoteroWeb, "close" ) ) ) ) );
    }
}
