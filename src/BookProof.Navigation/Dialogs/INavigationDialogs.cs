namespace Vipl.BookProof.Navigation;

/// <summary>Creates the Navigation views and requests their typed results from the current platform.</summary>
public interface INavigationDialogs<in TOwner> : IDialogPresenter<TOwner>
{
    Task<SourceLineChoice?> SourceLineAsync( TOwner owner, string path, int[] lengths, SourceLineChoice current ) =>
        ShowAsync<SourceLineChoice?>( owner, new SourceLineDialog( path, lengths, current ) );
}
