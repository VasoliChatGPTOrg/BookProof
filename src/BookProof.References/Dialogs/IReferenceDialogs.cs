using Avalonia;

namespace Vipl.BookProof.References;

/// <summary>The module selects its views and typed results. The host supplies localized command titles and platform services.</summary>
public interface IReferenceDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    string Title( string key );

    string ImportTitle => Title( "ImportBibliographicLibrary" );

    Task<ImmutableArray<byte>?> ReadCitationStyleFileAsync( Visual owner, CancellationToken ct );

    Task<ReferenceImportScope?> ImportReferencesAsync( TOwner owner, string filename, ReferenceImportPreview local, ReferenceImportPreview? project )
        => ShowAsync<ReferenceImportScope?>( owner, new ReferenceImportDialog( ImportTitle, filename, local, project ) );

    Task<CitationStyleChoice?> CitationStyleAsync( TOwner owner, CitationStyleOptions options ) =>
        ShowAsync<CitationStyleChoice?>( owner, new CitationStyleDialog( Title( "RibbonCitationStyle" ), options, ReadCitationStyleFileAsync ) );

    Task<bool?> RefreshCitationsAsync( TOwner owner, CitationRefreshPlan plan )
        => ShowAsync<bool?>( owner, new CitationRefreshDialog( Title( "RefreshCitationsTitle" ), plan ) );

    Task<string?> BibliographyHeadingAsync( TOwner owner, GeneratedBibliography preview, string intro, int citations )
        => ShowAsync<string?>( owner, new BibliographyDialog( Title( "RibbonBibliography" ), preview, intro, citations ) );

    Task<BibliographySettings?> BibliographySettingsAsync( TOwner owner, BibliographySettings saved, CitationStyleResolution style, ImmutableArray<BibliographicItem> records )
        => ShowAsync<BibliographySettings?>( owner, new BibliographySettingsDialog( Title( "RibbonBibliographySettings" ), saved, style.Option, style.Problem, records ) );

    Task<CitationInsertChoice?> CitationInsertAsync( TOwner owner, CitationInsertionContext context )
        => ShowAsync<CitationInsertChoice?>( owner, new CitationInsertDialog( Title( "RibbonAddCitation" ), context ) );

    Task<CitationItem[]?> CitationLinkAsync( TOwner owner, CitationLinkTarget target, IReadOnlyList<BibliographicItem> records )
        => ShowAsync<CitationItem[]?>( owner, new CitationLinkDialog( Title( "RibbonLinkExistingCitation" ), target, records ) );

    Task<CitationItem[]?> CitationEditAsync( TOwner owner, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
        => ShowAsync<CitationItem[]?>( owner, new CitationEditDialog( Title( "RibbonEditCitation" ), occurrence, records ) );

    Task<CitationUnlinkScope?> UnlinkCitationsAsync( TOwner owner, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
        => ShowAsync<CitationUnlinkScope?>( owner, new UnlinkCitationsDialog( Title( "RibbonUnlinkCitations" ), scopes, initial ) );

    Task<ReferenceLocation?> ReferenceUsageAsync( TOwner owner, ReferenceUsage usage ) => ShowAsync<ReferenceLocation?>( owner, new ReferenceUsageDialog( Title( "ReferenceUsageCommandTitle" ), usage ) );

    Task<Guid?> SourceCoordinatesAsync( TOwner owner, SourceCoordinateWorkbench workbench ) => ShowAsync<Guid?>( owner, new SourceCoordinatesDialog( Title( "SourceCoordinatesTitle" ), workbench ) );

    Task<EditionComparisonChoice?> EditionComparisonAsync( TOwner owner, EditionComparisonWorkbench workbench ) =>
        ShowAsync<EditionComparisonChoice?>( owner, new EditionComparisonDialog( Title( "EditionComparisonTitle" ), workbench ) );

    Task<ReferenceLocatorChoice?> ReferenceLocatorsAsync( TOwner owner, ReferenceLocatorWorkbench workbench ) =>
        ShowAsync<ReferenceLocatorChoice?>( owner, new ReferenceLocatorDialog( Title( "ReferenceLocatorsTitle" ), workbench ) );
}
