namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Shows the dialog content a module owns in a window of this application. The window takes the view's title, sizing
/// hints, classes and registered names, closes with the view's result and releases the work the view owns.
/// </summary>
internal sealed class DialogViewWindow : StudioDialog, IDisposable
{
    private readonly DialogView _view;

    internal DialogViewWindow( DialogView view )
        : base( view.Names )
    {
        _view = view;
        Name = view.Name;
        Title = view.Title;
        SizeToContent = view.SizeToContent;
        CanResize = view.CanResize;
        // The themes size and space a dialog by the class of its window.
        Classes.AddRange( view.Classes );
        view.FailureReport = ReportEventFailure;
        view.CloseRequested += Close;
        Opened += ( _, _ ) =>
        {
            // A dialog of the system or a palette that closes at the same moment can keep the window manager from giving this one the keyboard (#63).
            Activate();
            view.ReportOpened();
        };
        KeyDown += ( _, e ) => view.HandleKeyDown( e );
        Content = view;
    }

    /// <summary>Shows a dialog whose content a module owns, returns its result and releases the work the view owns.</summary>
    internal static async Task<T> ShowAsync<T>( Window owner, DialogView view )
    {
        using DialogViewWindow dialog = new( view );
        App.KeepOnScreen( dialog, owner );
        return await App.AskAsync( owner, () => dialog.ShowDialog<T>( owner ) );
    }

    public void Dispose() => _view.Dispose();
}
