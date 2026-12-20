namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// A feature creates its own dialog and chooses its result type. The host presents the view on the requested owner
/// and disposes it after completion, including cancellation and failure. The owner can be a native or in-app window.
/// </summary>
public interface IDialogPresenter<in TOwner>
{
    Task<TResult> ShowAsync<TResult>( TOwner owner, DialogView view );
}
