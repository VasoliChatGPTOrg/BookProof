namespace Vipl.BookProof.App;

/// <summary>
/// The Publishing workspace's own ribbon of the V17 reference (#600, following #465): Publication (metadata, cover, languages),
/// Preflight (EPUBCheck, style optimization, accessibility) and Export (Export EPUB, the print workspace for PDF, the publication
/// readiness dashboard). It places existing commands only: every refusal, confirmation and draft rule of those commands applies,
/// and there is no second export path.
/// </summary>
public sealed partial class StudioWindow
{
    private TabItem PublishingRibbonTab() => RibbonTab( StudioRibbonTab.Publishing,
        UiText.RibbonPublishing,
        Group( UiText.RibbonPublication,
            0,
            RibbonLarge( "metadata", UiText.Metadata, "metadata" ),
            Column( RibbonSmall( "book-cover", UiText.RibbonBookCover, "image" ), RibbonSmall( "manage-languages", UiText.RibbonManageLanguages, "languages" ) ),
            Column( RibbonSmall( "panel-publication", UiText.PublicationPanel, "panels" ) ) ),
        Group( UiText.RibbonPreflight,
            1,
            RibbonLarge( "validation-epubcheck", UiText.EpubCheck, "reviewed" ),
            Column( RibbonSmall( "optimize-styles", UiText.OptimizeStyles, "stylesheet" ), RibbonSmall( "accessibility-audit", UiText.RibbonAccessibilityAudit, "eye" ) ) ),
        Group( UiText.RibbonExportGroup,
            0,
            PrimaryExport(),
            Column( RibbonSmall( "workspace-print", UiText.RibbonPrintAndPdf, "print" ), RibbonSmall( "publication-readiness", UiText.PublicationReadinessCommandTitle, "validation" ) ) ) );

    /// <summary>Export EPUB is the workspace's primary action, as in the application menu.</summary>
    private Button PrimaryExport()
    {
        var export = RibbonLarge( "export", UiText.ExportEPUB, "export-epub" );
        export.Classes.Add( StudioClasses.Primary );
        return export;
    }
}
