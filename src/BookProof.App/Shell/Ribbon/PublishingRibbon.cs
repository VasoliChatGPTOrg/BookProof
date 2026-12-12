using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>
/// The Publishing workspace's own ribbon of the V17 reference (#600, following #465): Publication (metadata, cover, languages),
/// Preflight (EPUBCheck, style optimization, accessibility) and Export (Export EPUB, the print workspace for PDF, the publication
/// readiness dashboard). It places existing commands only: every refusal, confirmation and draft rule of those commands applies,
/// and there is no second export path.
/// </summary>
internal static class PublishingRibbon
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new RibbonPage( StudioRibbonTab.Publishing, 140, () => UiText.RibbonPublishing ) );
        services.AddRibbonGroup( StudioRibbonTab.Publishing,
            "publication",
            10,
            () => new( UiText.RibbonPublication,
                0,
                new RibbonButton( "metadata", UiText.Metadata, "metadata", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "book-cover", UiText.RibbonBookCover, "image", RibbonCommandSize.Small ), new RibbonButton( "manage-languages", UiText.RibbonManageLanguages, "languages", RibbonCommandSize.Small ) ),
                new RibbonColumn( new RibbonButton( "panel-publication", UiText.PublicationPanel, "panels", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Publishing,
            "preflight",
            20,
            () => new( UiText.RibbonPreflight,
                1,
                new RibbonButton( "validation-epubcheck", UiText.EpubCheck, "reviewed", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( "optimize-styles", UiText.OptimizeStyles, "stylesheet", RibbonCommandSize.Small ), new RibbonButton( "accessibility-audit", UiText.RibbonAccessibilityAudit, "eye", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Publishing,
            "export",
            30,
            () => new( UiText.RibbonExportGroup,
                0,
                new RibbonButton( "export", UiText.ExportEPUB, "export-epub", RibbonCommandSize.Large, Primary: true ),
                new RibbonColumn( new RibbonButton( "workspace-print", UiText.RibbonPrintAndPdf, "print", RibbonCommandSize.Small ), new RibbonButton( "publication-readiness", UiText.PublicationReadinessCommandTitle, "validation", RibbonCommandSize.Small ) ) ) );
    }
}
