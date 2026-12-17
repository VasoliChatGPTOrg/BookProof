using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelSourceWork.
    private readonly LatestOperation _sourceWork = new();

    internal Task SourceNavigationTask { get; private set; } = Task.CompletedTask;

    private void CancelSourceWork() => _sourceWork.Cancel();

    private SourceNavigator Navigator => field ??= new( SourceSelectionHost );

    private async Task NavigateSourceAsync( SourceAction action )
    {
        var context = Selections.CaptureCode();
        using var operation = _sourceWork.Begin();
        try
        {
            await Navigator.NavigateAsync( context, action, operation.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, UiText.Source, UiText.SourceNavigationUnavailableMessage );
            if ( !_closed && operation.IsCurrent && failure is not null )
            {
                GlobalStatus.Text = failure;
            }
        }
    }

    private void SelectSourceRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range )
    {
        CodeView.Tools.GetValueOrDefault( editor )?.Features.Reveal( range.Offset, range.Length );
        editor.Select( range.Offset, range.Length );
        editor.CaretOffset = range.Offset;
        editor.TextArea.Focus();
        Linked.RevealCodeCaret( buffer.Side, editor );
    }

    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = ( _, e ) => Events.Start( async () =>
        {
            var id = _commandRouter.Shortcut( e, true );
            if ( id is null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SourceNavigationTask = ExecuteAsync( id );
            await SourceNavigationTask;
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
