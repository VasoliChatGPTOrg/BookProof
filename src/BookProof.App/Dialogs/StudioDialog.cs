using System.Runtime.ExceptionServices;
using Avalonia.Threading;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// The window of a dialog. The application's own dialogs derive from it and build their content with the shared dialog
/// parts; <see cref="DialogViewWindow"/> shows the dialog content that a module owns.
/// </summary>
internal class StudioDialog : Window
{
    internal StudioDialog()
        : this( new NameScope() )
    {
    }

    /// <summary>A window that registers its controls in <paramref name="names"/>: its own, or those of the view it shows.</summary>
    private protected StudioDialog( NameScope names )
    {
        NameScope.SetNameScope( this, names );
        Classes.Add( StudioClasses.Studio );
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // A dialog that owns background work implements IDisposable; closing is where it is released.
        Closed += ( _, _ ) => ( this as IDisposable )?.Dispose();
    }

    /// <summary>The entry point for asynchronous work that an event of this dialog starts; the owner window reports a failure.</summary>
    protected EventWork Events => field ??= new( ReportEventFailure );

    private protected void ReportEventFailure( Exception error )
    {
        if ( Owner is StudioWindow owner )
        {
            owner.ReportEventFailure( error );
            return;
        }

        // Without a studio owner there is no status line; the dispatcher receives the failure as from an async handler.
        Dispatcher.UIThread.Post( () => ExceptionDispatchInfo.Throw( error ) );
    }
}
