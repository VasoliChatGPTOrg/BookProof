namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Shows the dialog content a module owns in a window of this application. The window takes the view's title, sizing
/// hints, classes and registered names, closes with the view's result and releases the work the view owns.
/// </summary>
internal class DialogViewWindow : StudioDialog, IDisposable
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
        Opened += ( _, _ ) => view.ReportOpened();
        Content = view;
    }

    /// <summary>Shows a dialog whose content a module owns, returns its result and releases the work the view owns.</summary>
    internal static async Task<T> ShowAsync<T>( Window owner, DialogView view )
    {
        using DialogViewWindow dialog = new( view );
        return await dialog.ShowDialog<T>( owner );
    }

    public void Dispose()
    {
        Dispose( true );
        GC.SuppressFinalize( this );
    }

    protected virtual void Dispose( bool disposing )
    {
        if ( disposing )
        {
            _view.Dispose();
        }
    }
}
