namespace Vipl.BookProof.Reading;

/// <summary>Creates the Reading views and requests their typed results from the current platform.</summary>
public interface IReadingDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<AnnotationNoteChoice?> AnnotationNoteAsync( TOwner owner, string excerpt, string? note, string color ) =>
        ShowAsync<AnnotationNoteChoice?>( owner, new AnnotationNoteDialog( excerpt, note, color ) );

    Task<string?> BookmarkNameAsync( TOwner owner, BookBookmark bookmark ) =>
        ShowAsync<string?>( owner, new BookmarkNameDialog( bookmark ) );

    /// <summary>The index of the chosen source page, or null when cancelled.</summary>
    Task<int?> SourcePageAsync( TOwner owner, SourcePageRequest request ) =>
        ShowAsync<int?>( owner, new SourcePageDialog( request ) );
}
