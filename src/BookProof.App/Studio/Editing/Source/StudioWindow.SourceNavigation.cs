using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelSourceWork.
    private readonly LatestOperation _sourceWork = new();

    private void CancelSourceWork() => _sourceWork.Cancel();

    internal SourceNavigator Navigator => field ??= new( SourceSelectionHost, _sourceWork );

    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = ( _, e ) => Events.Start( async () =>
        {
            var id = _commandRouter.Shortcut( e, true );
            if ( id is null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            await ExecuteAsync( id );
        } );
        editor.AddHandler( KeyDownEvent, handler, RoutingStrategies.Tunnel );
        Views.Register( () => editor.RemoveHandler( KeyDownEvent, handler ) );
    }

    private async Task FindSourceAsync( bool replace )
    {
        await FocusToolAsync( WorkspaceDockingState.FindPane );
        _findPanel.FocusSource( replace );
    }
}
