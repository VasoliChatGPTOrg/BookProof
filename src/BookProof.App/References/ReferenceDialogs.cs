using Vipl.BookProof.App.Dialogs.Coordinates;
using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.References;

internal enum ReferenceImportScope
{
    Project, Local
}

/// <summary>The saved selection, available styles and sample from the same project snapshot.</summary>
internal sealed record CitationStyleOptions( ImmutableArray<CitationStyleOption> Bundled, CitationStyleResolution Saved, string? Locale, CitationStylePreview Preview )
{
    internal static CitationStyleOptions Read( CitationLibrary library, Book revision, CancellationToken ct ) =>
        new( CitationStyleCatalog.Bundled, CitationStyleCatalog.Resolve( library, ct ), library.StyleLocale, new( library, revision, ct ) );
}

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
    private const string CitationStylePattern = "*.csl";

    public Task<ReferenceImportScope?> ImportReferencesAsync( Window owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project )
        => new ReferenceImportDialog( filename, local, project ).ShowDialog<ReferenceImportScope?>( owner );

    public async Task<CitationStyleChoice?> CitationStyleAsync( Window owner, CitationStyleOptions options )
    {
        using var dialog = new CitationStyleDialog( options, ReadCitationStyleFileAsync );
        return await dialog.ShowDialog<CitationStyleChoice?>( owner );
    }

    public Task<bool?> RefreshCitationsAsync( Window owner, CitationRefreshPlan plan )
        => new CitationRefreshDialog( plan ).ShowDialog<bool?>( owner );

    public Task<string?> BibliographyHeadingAsync( Window owner, GeneratedBibliography preview, string intro, int citations )
        => new BibliographyDialog( preview, intro, citations ).ShowDialog<string?>( owner );

    public Task<BibliographySettings?> BibliographySettingsAsync( Window owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records )
        => new BibliographySettingsDialog( saved, style.Option, style.Problem, records ).ShowDialog<BibliographySettings?>( owner );

    public Task<CitationInsertChoice?> CitationInsertAsync( Window owner, CitationInsertionContext context )
        => new CitationInsertDialog( context ).ShowDialog<CitationInsertChoice?>( owner );

    public Task<CitationItem[]?> CitationLinkAsync( Window owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
        => new CitationLinkDialog( target, records ).ShowDialog<CitationItem[]?>( owner );

    public Task<CitationItem[]?> CitationEditAsync( Window owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
        => new CitationEditDialog( occurrence, records ).ShowDialog<CitationItem[]?>( owner );

    public Task<CitationUnlinkScope?> UnlinkCitationsAsync( Window owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
        => new UnlinkCitationsDialog( scopes, initial ).ShowDialog<CitationUnlinkScope?>( owner );

    public Task<ReferenceLocation?> ReferenceUsageAsync( Window owner, ReferenceUsage usage ) => new ReferenceUsageDialog( usage ).ShowDialog<ReferenceLocation?>( owner );

    public Task<Guid?> SourceCoordinatesAsync( Window owner, SourceCoordinateWorkbench workbench ) => new SourceCoordinatesDialog( workbench ).ShowDialog<Guid?>( owner );

    public Task<EditionComparisonChoice?> EditionComparisonAsync( Window owner, EditionComparisonWorkbench workbench ) =>
        new EditionComparisonDialog( workbench ).ShowDialog<EditionComparisonChoice?>( owner );

    public Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( Window owner, ReferenceLocatorWorkbench workbench ) =>
        new ReferenceLocatorDialog( workbench ).ShowDialog<ReferenceLocatorChoice?>( owner );

    /// <summary>The bytes of a CSL file picked from the dialog, within the resource size limit; null when the reader cancels.</summary>
    private async Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Window owner, CancellationToken ct )
    {
        if ( TopLevel.GetTopLevel( owner ) is not { } top
            || await storage.PickAsync( top.StorageProvider, ReferenceUiText.CitationStyleImport, [ CitationStylePattern ] ) is not { } path )
            return null;
        return await storage.ReadResourceAsync( path, ct );
    }
}
