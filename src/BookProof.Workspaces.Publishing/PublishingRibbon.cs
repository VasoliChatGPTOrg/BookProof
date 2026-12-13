using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Publishing;

/// <summary>
/// The Publishing workspace's own ribbon of the V17 reference (#600, following #465): Publication (metadata, cover, languages),
/// Preflight (EPUBCheck, style optimization, accessibility) and Export (Export EPUB, the print workspace for PDF, the publication
/// readiness dashboard). It places existing commands only: every refusal, confirmation and draft rule of those commands applies,
/// and there is no second export path.
/// </summary>
internal static class PublishingRibbon
{
    internal static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Publishing;
        return new( new( tab, 140, () => text( "RibbonPublishing" ) ),
            new RibbonSection( tab, "publication", 10, Publication ),
            new RibbonSection( tab, "preflight", 20, Preflight ),
            new RibbonSection( tab, "export", 30, Export ) );

        RibbonGroupContent Publication() => new( text( "RibbonPublication" ),
            0,
            Large( "metadata", text( "Metadata" ), "metadata" ),
            Column( ( "book-cover", text( "RibbonBookCover" ), "image" ), ( "manage-languages", text( "RibbonManageLanguages" ), "languages" ) ),
            Column( ( "panel-publication", text( "PublicationPanel" ), "panels" ) ) );

        RibbonGroupContent Preflight() => new( text( "RibbonPreflight" ),
            1,
            Large( "validation-epubcheck", text( "EpubCheck" ), "reviewed" ),
            Column( ( "optimize-styles", text( "OptimizeStyles" ), "stylesheet" ), ( "accessibility-audit", text( "RibbonAccessibilityAudit" ), "eye" ) ) );

        RibbonGroupContent Export() => new( text( "RibbonExportGroup" ),
            0,
            Large( "export", text( "ExportEPUB" ), "export-epub", primary: true ),
            Column( ( "workspace-print", text( "RibbonPrintAndPdf" ), "print" ), ( "publication-readiness", text( "PublicationReadinessCommandTitle" ), "validation" ) ) );
    }

    private static RibbonButton Large( string id, string label, string icon, bool primary = false ) =>
        new( id, label, icon, RibbonCommandSize.Large, Primary: primary );

    private static RibbonColumn Column( params ( string Id, string Label, string Icon )[] commands ) =>
        new( [ .. commands.Select( command => new RibbonButton( command.Id, command.Label, command.Icon, RibbonCommandSize.Small ) ) ] );
}
