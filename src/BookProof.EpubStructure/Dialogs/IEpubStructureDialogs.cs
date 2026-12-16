using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Editors and choices for the revision's package and navigation documents.</summary>
public interface IEpubStructureDialogs<in TOwner>
{
    Task<BookCoverChoice?> BookCoverAsync( TOwner owner, BookCoverState state );

    /// <summary>The edited manifest items, or null when cancelled.</summary>
    Task<ImmutableArray<ManifestItem>?> ManifestAsync( TOwner owner, ManifestForm form );

    /// <summary>The edited page list, or null when cancelled.</summary>
    Task<ImmutableArray<PageListEntry>?> PageListAsync( TOwner owner, PageListDialogRequest request );

    Task<int?> TocLevelAsync( TOwner owner );

    Task<MetadataForm?> MetadataAsync( TOwner owner, MetadataForm current );

    Task<TocForm?> TableOfContentsAsync( TOwner owner, TocDialogRequest request );

    /// <summary>Shows the contents, spine and manifest as linked lists; the node to open or the command to run, or null.</summary>
    Task<StructureOverviewChoice?> StructureOverviewAsync( TOwner owner, StructureOverviewRequest request );
}
