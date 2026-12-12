using Vipl.BookProof.App.Dialogs.Coordinates;
using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App.References;

internal interface IReferenceDialogs
{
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

internal sealed class ReferenceDialogs : IReferenceDialogs
{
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
}
