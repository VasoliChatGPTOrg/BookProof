using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Runs the command of a pressed shortcut in the workspace, its floating tools and its source editors.</summary>
public sealed class WorkspaceShortcuts( CommandRouter commands, Action<string> start )
{
    /// <summary>
    /// The outline has its own shortcuts while it has the focus. The commands in <paramref name="documentCommands"/> run before an editor
    /// handles the key, and only when <paramref name="enterDocument"/> finds the document they act on.
    /// </summary>
    public void Attach( Control workspace, Control? outline, IReadOnlyCollection<string> documentCommands, Func<bool> enterDocument )
    {
        workspace.AddHandler( InputElement.KeyDownEvent, MoveBetweenChanges, RoutingStrategies.Tunnel, true );
        workspace.AddHandler( InputElement.KeyDownEvent, RunInDocument, RoutingStrategies.Tunnel );
        workspace.KeyDown += ( _, e ) =>
        {
            if ( outline is { IsKeyboardFocusWithin: true } && commands.ExplorerShortcut( e ) is { } refresh )
            {
                Run( refresh, e );
            }
            else if ( !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && commands.Shortcut( e ) is { } id && !documentCommands.Contains( id ) )
            {
                Run( id, e );
            }
        };
        return;

        // Alt with an arrow moves between the changes from an editor too. A choice opens its own list with it.
        void MoveBetweenChanges( object? sender, KeyEventArgs e )
        {
            if ( e is { KeyModifiers: KeyModifiers.Alt, Key: Key.Down or Key.Up } && ( e.Source as Visual )?.FindAncestorOfType<ComboBox>( true ) is null )
            {
                Run( commands.Shortcut( e ), e );
            }
        }

        void RunInDocument( object? sender, KeyEventArgs e )
        {
            if ( commands.Shortcut( e ) is { } id && documentCommands.Contains( id ) && enterDocument() )
            {
                Run( id, e );
            }
        }
    }

    /// <summary>A floating tool passes on what it does not handle itself; only shortcuts with the command key act on the workspace.</summary>
    public void RunFromTool( KeyEventArgs e )
    {
        if ( !e.Handled && !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
        {
            Run( commands.Shortcut( e ), e );
        }
    }

    /// <summary>The source shortcuts act on <paramref name="editor"/>, so <paramref name="enter"/> makes it the active one first or leaves the key to it.</summary>
    public IDisposable AttachSource( Interactive editor, Func<bool> enter )
    {
        return editor.AddDisposableHandler( InputElement.KeyDownEvent, RunInSource, RoutingStrategies.Tunnel );

        void RunInSource( object? sender, KeyEventArgs e )
        {
            if ( commands.Shortcut( e, true ) is { } id && enter() )
            {
                Run( id, e );
            }
        }
    }

    private void Run( string? id, KeyEventArgs e )
    {
        if ( id is null )
            return;
        e.Handled = true;
        start( id );
    }
}
