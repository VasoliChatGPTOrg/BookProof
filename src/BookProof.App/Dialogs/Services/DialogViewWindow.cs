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
        Title = view.Title;
        SizeToContent = view.SizeToContent;
        CanResize = view.CanResize;
        // The themes size and space a dialog by the class of its window.
        Classes.AddRange( view.Classes );
        view.FailureReport = ReportEventFailure;
        view.CloseRequested += Close;
        Content = view;
    }

    public void Dispose() => _view.Dispose();
}
