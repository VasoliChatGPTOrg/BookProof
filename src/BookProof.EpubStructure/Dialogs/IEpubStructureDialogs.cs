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

    Task<bool> ReviewSpineMoveAsync( TOwner owner, SpineMoveReview review ) =>
        ShowAsync<bool>( owner, new SpineMoveDialog( review ) );

    Task<int?> TocLevelAsync( TOwner owner ) =>
        ShowAsync<int?>( owner, new TocLevelDialog() );

    /// <summary>The edited metadata, or null when cancelled; the keyboard starts at the value that the reader asked for.</summary>
    Task<MetadataForm?> MetadataAsync( TOwner owner, MetadataForm current, MetadataValue first ) =>
        ShowAsync<MetadataForm?>( owner, new MetadataDialog( current, first ) );

    Task<TocForm?> TableOfContentsAsync( TOwner owner, TocDialogRequest request ) =>
        ShowAsync<TocForm?>( owner, new TableOfContentsDialog( request ) );
}
