using System.Runtime.ExceptionServices;
using Avalonia.Input;
using Avalonia.Threading;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// The content of a dialog that a module owns: its title, fields, actions and result. It is an ordinary control, so the
/// same view runs where the application has native windows and where one view shows its dialogs as panels. The host
/// shows it in a window of its own kind, applies the view's classes to that window and closes it when the view asks.
/// </summary>
public class DialogView : ContentControl, IDisposable
{
    private readonly CancellationTokenSource _closing = new();

    protected DialogView()
    {
        Closing = _closing.Token;
        Forms = new( Close );
        NameScope.SetNameScope( this, Forms.Names );
    }

    /// <summary>The view takes the place of the window's content; it has no template or chrome of its own.</summary>
    protected override Type StyleKeyOverride => typeof( ContentControl );

    /// <summary>The caption of the window that shows the view.</summary>
    public string? Title { get; protected set; }

    /// <summary>How the window that shows the view fits its content; the theme gives the other dimensions.</summary>
    public SizeToContent SizeToContent { get; protected init; }

    /// <summary>Whether the user may resize the window that shows the view.</summary>
    public bool CanResize { get; protected init; }

    /// <summary>The names of the view's registered controls, which the window that shows it adopts.</summary>
    public NameScope Names => Forms.Names;

    /// <summary>The parts every dialog shares, bound to this view's names and its <see cref="Close"/>.</summary>
    protected DialogForms Forms { get; }

    /// <summary>
    /// Where the failure of asynchronous work an event of this view started is reported. The host sets it to its own
    /// report; until then the dispatcher receives the failure as from an async handler.
    /// </summary>
    public Action<Exception> FailureReport { get; set; } = failure => Dispatcher.UIThread.Post( () => ExceptionDispatchInfo.Throw( failure ) );

    /// <summary>The entry point for asynchronous work that an event of this view starts.</summary>
    protected EventWork Events => field ??= new( failure => FailureReport( failure ) );

    /// <summary>Raised when the view is done; the argument is its result, or <see langword="null"/> when the user cancelled.</summary>
    public event Action<object?>? CloseRequested;

    /// <summary>Raised when the window that shows the view has opened; a view starts its first work or takes focus here.</summary>
    public event EventHandler? Opened;

    /// <summary>The host reports that the window that shows the view has opened.</summary>
    public void ReportOpened() => Opened?.Invoke( this, EventArgs.Empty );

    /// <summary>A key received by the host, even when no control in this view has focus.</summary>
    protected event Action<KeyEventArgs>? WindowKeyDown;

    /// <summary>Forwards the original event so the view can mark it handled.</summary>
    public void HandleKeyDown( KeyEventArgs e ) => WindowKeyDown?.Invoke( e );

    /// <summary>Asks the host to close the dialog with <paramref name="result"/>.</summary>
    public void Close( object? result = null ) => CloseRequested?.Invoke( result );

    /// <summary>Releases the work the view owns; the host calls it when the window that shows the view has closed.</summary>
    public void Dispose()
    {
        Dispose( true );
        GC.SuppressFinalize( this );
    }

    /// <summary>
    /// Cancelled when the window that showed the view has closed. The work a view starts observes it, so a view needs no
    /// cancellation source of its own for the lifetime of its window.
    /// </summary>
    protected CancellationToken Closing { get; }

    /// <summary>Whether the window that showed the view has closed; late results of the view's work are dropped then.</summary>
    protected bool IsClosed { get; private set; }

    /// <summary>A view that owns further background work releases it here and then calls the base, which cancels <see cref="Closing"/>.</summary>
    protected virtual void Dispose( bool disposing )
    {
        if ( IsClosed )
            return;

        IsClosed = true;
        _closing.Cancel();
        _closing.Dispose();
    }
}
