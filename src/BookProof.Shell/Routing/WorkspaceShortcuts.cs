using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Shell.Routing;

/// <summary>Runs the command of a pressed shortcut in the workspace, its floating tools and its source editors.</summary>
public sealed class WorkspaceShortcuts( CommandRouter commands, Action<string> start )
{
    /// <summary>
    /// The outline has its own shortcuts while it has the focus. The commands in <paramref name="formatting"/> run only while a document
    /// has the focus, and before its editor handles the key.
    /// </summary>
    public void Attach( Control workspace, Control outline, IReadOnlyCollection<string> formatting, Func<bool> documentFocused )
    {
        workspace.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
        {
            // Alt with an arrow moves between the changes from an editor too. A choice opens its own list with it.
            if ( e is { KeyModifiers: KeyModifiers.Alt, Key: Key.Down or Key.Up } && ( e.Source as Visual )?.FindAncestorOfType<ComboBox>( true ) is null )
            {
                Run( commands.Shortcut( e ), e );
            }
        },
            RoutingStrategies.Tunnel,
            true );
        workspace.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) =>
        {
            if ( commands.Shortcut( e ) is { } id && formatting.Contains( id ) && documentFocused() )
            {
                Run( id, e );
            }
        },
            RoutingStrategies.Tunnel );
        workspace.KeyDown += ( _, e ) =>
        {
            if ( outline.IsKeyboardFocusWithin && commands.ExplorerShortcut( e ) is { } refresh )
            {
                Run( refresh, e );
            }
            else if ( !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && commands.Shortcut( e ) is { } id && !formatting.Contains( id ) )
            {
                Run( id, e );
            }
        };
    }

    /// <summary>A floating tool passes on what it does not handle itself; only shortcuts with the command key act on the workspace.</summary>
    public void RunFromTool( KeyEventArgs e )
    {
        if ( !e.Handled && !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
        {
            Run( commands.Shortcut( e ), e );
        }
    }

    /// <summary>The source shortcuts act on <paramref name="editor"/>, so <paramref name="activate"/> makes it the active one first.</summary>
    public IDisposable AttachSource( Interactive editor, Action activate ) => editor.AddDisposableHandler( InputElement.KeyDownEvent,
        ( _, e ) =>
    {
        if ( commands.Shortcut( e, true ) is { } id )
        {
            activate();
            Run( id, e );
        }
    },
        RoutingStrategies.Tunnel );

    private void Run( string? id, KeyEventArgs e )
    {
        if ( id is null )
            return;
        e.Handled = true;
        start( id );
    }
}
