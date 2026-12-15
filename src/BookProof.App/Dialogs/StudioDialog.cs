using System.Runtime.ExceptionServices;
using Avalonia.Threading;

namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// The window of a dialog. The application's own dialogs derive from it and build their content with the shared dialog
/// parts; <see cref="DialogViewWindow"/> shows the dialog content that a module owns.
/// </summary>
internal class StudioDialog : Window
{
    private readonly DialogForms _forms;

    internal StudioDialog()
        : this( new NameScope() )
    {
    }

    /// <summary>A window that registers its controls in <paramref name="names"/>: its own, or those of the view it shows.</summary>
    private protected StudioDialog( NameScope names )
    {
        _forms = new( Close, names );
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

    protected T Register<T>( string name, T control, string? label = null ) where T : Control => _forms.Register( name, control, label );

    protected Button CancelButton() => _forms.CancelButton();

    protected TextBox TextField( string name, string value, string label ) => _forms.TextField( name, value, label );

    protected ComboBox ChoiceField<T>( string name, DialogOption<T>[] options, T current, string label ) => _forms.ChoiceField( name, options, current, label );

    /// <summary>The default button, which closes the dialog with the result that <paramref name="result"/> produces.</summary>
    protected Button PrimaryButton( string label, Func<object?> result ) => _forms.PrimaryButton( label, result );

    /// <summary>The shared shell with Cancel and the primary button under scrolling fields.</summary>
    protected DockPanel ScrollingForm( IEnumerable<Control> heading, Button primary, Control fields, params Button[] secondary ) =>
        _forms.ScrollingForm( heading, primary, fields, secondary );

    /// <summary>The shared shell with Cancel and the primary button under a preview that takes the remaining space.</summary>
    protected DockPanel PreviewForm( IEnumerable<Control> heading, Button primary, Control preview, params Button[] secondary ) =>
        _forms.PreviewForm( heading, primary, preview, secondary );

    /// <summary>A named list whose rows wrap inside its width.</summary>
    protected ListBox WrappedList( string name, string label ) => _forms.WrappedList( name, label );

    /// <summary>A named button that runs <paramref name="action"/> inside the dialog.</summary>
    protected Button ActionButton( string name, string label, Action action ) => _forms.ActionButton( name, label, action );
}
