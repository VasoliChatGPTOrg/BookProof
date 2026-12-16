using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.References;

internal interface IReferenceDialogs
{
    Task<ReferenceImportScope?> ImportReferencesAsync( Window owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project );

    Task<CitationStyleChoice?> CitationStyleAsync( Window owner, CitationStyleOptions options );

    Task<bool?> RefreshCitationsAsync( Window owner, CitationRefreshPlan plan );

    Task<string?> BibliographyHeadingAsync( Window owner, GeneratedBibliography preview, string intro, int citations );

    Task<BibliographySettings?> BibliographySettingsAsync( Window owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records );

    /// <summary>The records and placement of a new citation at the described position, or null when cancelled.</summary>
    Task<CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context );

    Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records );

    Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records );

    Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial );

    /// <summary>Shows the library's records with the places that cite them; the place to open, or null.</summary>
    Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage );

    /// <summary>Captures and verifies source coordinates through the workbench (#607); the coordinate to show, or null.</summary>
    Task<Guid?> SourceCoordinatesAsync( Window owner, SourceCoordinateWorkbench workbench );

    Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, ReferenceLocatorWorkbench workbench );

    /// <summary>Compares editions by canonical references and correspondences (#609); the matches to show, or null.</summary>
    Task<EditionComparisonChoice?> EditionComparisonAsync( Window owner, EditionComparisonWorkbench workbench );
}

internal sealed class ReferenceDialogs( IWorkspaceStorage storage ) : IReferenceDialogs
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton<IReferenceDialogs, ReferenceDialogs>();
    }

    private const string CitationStylePattern = "*.csl";

    public Task<ReferenceImportScope?> ImportReferencesAsync( Window owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project )
        => DialogViewWindow.ShowAsync<ReferenceImportScope?>( owner, new ReferenceImportDialog( UiText.ImportBibliographicLibrary, filename, local, project ) );

    public async Task<CitationStyleChoice?> CitationStyleAsync( Window owner, CitationStyleOptions options )
    {
        return await DialogViewWindow.ShowAsync<CitationStyleChoice?>( owner, new CitationStyleDialog( UiText.RibbonCitationStyle, options, ReadCitationStyleFileAsync ) );
    }

    public Task<bool?> RefreshCitationsAsync( Window owner, CitationRefreshPlan plan )
        => DialogViewWindow.ShowAsync<bool?>( owner, new CitationRefreshDialog( UiText.RefreshCitationsTitle, plan ) );

    public Task<string?> BibliographyHeadingAsync( Window owner, GeneratedBibliography preview, string intro, int citations )
        => DialogViewWindow.ShowAsync<string?>( owner, new BibliographyDialog( UiText.RibbonBibliography, preview, intro, citations ) );

    public Task<BibliographySettings?> BibliographySettingsAsync( Window owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records )
        => DialogViewWindow.ShowAsync<BibliographySettings?>( owner, new BibliographySettingsDialog( UiText.RibbonBibliographySettings, saved, style.Option, style.Problem, records ) );

    public Task<CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context )
        => DialogViewWindow.ShowAsync<CitationInsertChoice?>( owner, new CitationInsertDialog( UiText.RibbonAddCitation, context ) );

    public Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
        => DialogViewWindow.ShowAsync<CitationItem[]?>( owner, new CitationLinkDialog( UiText.RibbonLinkExistingCitation, target, records ) );

    public Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
        => DialogViewWindow.ShowAsync<CitationItem[]?>( owner, new CitationEditDialog( UiText.RibbonEditCitation, occurrence, records ) );

    public Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
        => DialogViewWindow.ShowAsync<CitationUnlinkScope?>( owner, new UnlinkCitationsDialog( UiText.RibbonUnlinkCitations, scopes, initial ) );

    public Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage ) => DialogViewWindow.ShowAsync<ReferenceLocation?>( owner, new ReferenceUsageDialog( UiText.ReferenceUsageCommandTitle, usage ) );

    public Task<Guid?> SourceCoordinatesAsync( Window owner, SourceCoordinateWorkbench workbench ) => DialogViewWindow.ShowAsync<Guid?>( owner, new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );

    public Task<EditionComparisonChoice?> EditionComparisonAsync( Window owner, EditionComparisonWorkbench workbench ) =>
        DialogViewWindow.ShowAsync<EditionComparisonChoice?>( owner, new EditionComparisonDialog( UiText.EditionComparisonTitle, workbench ) );

    public Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, ReferenceLocatorWorkbench workbench ) =>
        DialogViewWindow.ShowAsync<ReferenceLocatorChoice?>( owner, new ReferenceLocatorDialog( UiText.ReferenceLocatorsTitle, workbench ) );

    /// <summary>The bytes of a CSL file picked from the dialog, within the resource size limit; null when the reader cancels.</summary>
    private async Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Visual owner, CancellationToken ct )
    {
        if ( TopLevel.GetTopLevel( owner ) is not { } top
            || await storage.PickAsync( top.StorageProvider, ReferenceUiText.CitationStyleImport, [ CitationStylePattern ] ) is not { } path )
            return null;
        return await storage.ReadResourceAsync( path, ct );
    }
}
