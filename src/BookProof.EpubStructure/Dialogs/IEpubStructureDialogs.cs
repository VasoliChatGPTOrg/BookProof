using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Editors and choices for the revision's package and navigation documents.</summary>
public interface IEpubStructureDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<BookCoverChoice?> BookCoverAsync( TOwner owner, BookCoverState state ) =>
        ShowAsync<BookCoverChoice?>( owner, new BookCoverDialog( state ) );

    /// <summary>The edited manifest items, or null when cancelled.</summary>
    Task<ImmutableArray<ManifestItem>?> ManifestAsync( TOwner owner, ManifestForm form ) =>
        ShowAsync<ImmutableArray<ManifestItem>?>( owner, new ManifestDialog( form ) );

    /// <summary>The edited page list, or null when cancelled.</summary>
    Task<ImmutableArray<PageListEntry>?> PageListAsync( TOwner owner, PageListDialogRequest request ) =>
        ShowAsync<ImmutableArray<PageListEntry>?>( owner, new PageListDialog( request ) );

    Task<FileNameChoice?> FileNameAsync( TOwner owner, FileNameRequest request ) =>
        ShowAsync<FileNameChoice?>( owner, new FileNameDialog( request ) );

    Task<int?> TocLevelAsync( TOwner owner ) =>
        ShowAsync<int?>( owner, new TocLevelDialog() );

    Task<MetadataForm?> MetadataAsync( TOwner owner, MetadataForm current ) =>
        ShowAsync<MetadataForm?>( owner, new MetadataDialog( current ) );

    Task<TocForm?> TableOfContentsAsync( TOwner owner, TocDialogRequest request ) =>
        ShowAsync<TocForm?>( owner, new TableOfContentsDialog( request ) );

    /// <summary>Shows the contents, spine and manifest as linked lists; the node to open or the command to run, or null.</summary>
    Task<StructureOverviewChoice?> StructureOverviewAsync( TOwner owner, StructureOverviewRequest request ) =>
        ShowAsync<StructureOverviewChoice?>( owner, new StructureOverviewDialog( request ) );
}
