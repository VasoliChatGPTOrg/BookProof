namespace Vipl.BookProof.EpubStructure;

/// <summary>Editors and choices for the revision's package and navigation documents.</summary>
public interface IEpubStructureDialogs
{
    Task<BookCoverChoice?> BookCoverAsync( Window owner, BookCoverState state );

    /// <summary>The edited manifest items, or null when cancelled.</summary>
    Task<ImmutableArray<ManifestItem>?> ManifestAsync( Window owner, ManifestForm form );

    /// <summary>The edited page list, or null when cancelled.</summary>
    Task<ImmutableArray<PageListEntry>?> PageListAsync( Window owner, PageListDialogRequest request );

    Task<int?> TocLevelAsync( Window owner );

    Task<MetadataForm?> MetadataAsync( Window owner, MetadataForm current );

    Task<TocForm?> TableOfContentsAsync( Window owner, TocDialogRequest request );

    /// <summary>Shows the contents, spine and manifest as linked lists; the node to open or the command to run, or null.</summary>
    Task<StructureOverviewChoice?> StructureOverviewAsync( Window owner, StructureOverviewRequest request );
}
