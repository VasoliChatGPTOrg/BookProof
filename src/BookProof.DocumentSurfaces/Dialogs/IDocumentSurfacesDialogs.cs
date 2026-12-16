namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Creates the DocumentSurfaces views and requests their typed results from the current platform.</summary>
public interface IDocumentSurfacesDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<SourceViewChoice?> SourceViewAsync( TOwner owner, SourceViewChoice current ) =>
        ShowAsync<SourceViewChoice?>( owner, new SourceViewDialog( current ) );

    Task<PresentationChoice?> PresentationAsync( TOwner owner, DocumentPresentation paper, double zoom ) =>
        ShowAsync<PresentationChoice?>( owner, new PresentationDialog( paper, zoom ) );

    Task<ReadingPreferences?> ReadingAsync( TOwner owner, ReadingPreferences current, DocumentPresentation book ) =>
        ShowAsync<ReadingPreferences?>( owner, new ReadingSettingsDialog( current, book ) );

    Task<string?> ColorAsync( TOwner owner ) =>
        ShowAsync<string?>( owner, new RibbonColorDialog() );
}
