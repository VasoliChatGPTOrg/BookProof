using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.UI.Controls;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // docs/NAVIGATION.md: Alt+Up and Alt+Down move within the changes. b4a9554e6: a formatting shortcut acts on the focused document.
    // e6dc29420 (#646, #679): the outline has shortcuts of its own. #581 (TD-28): StudioWindow routed these keys itself, so only the GUI
    // suite could check them. A key must run one command, and a control that uses the key itself must keep it.
    [ AvaloniaFact( DisplayName = "A shortcut runs one command where it applies and leaves other keys to the focused control" ) ]
    public void RoutesShortcuts()
    {
        List<string> started = [];
        WorkspaceShortcuts shortcuts = new( ShortcutRouter(), started.Add );
        TreeView outline = new()
        {
            Focusable = true
        };
        TextBox document = new();
        ComboBox choice = new();
        StackPanel workspace = new()
        {
            Children = { outline, document, choice }
        };
        shortcuts.Attach( workspace, outline, [ "bold" ], () => document.IsKeyboardFocusWithin );
        Window window = new()
        {
            Content = workspace
        };
        window.Show();
        var command = ShortcutConvention.Current.CommandKey;

        document.Focus();
        Assert.True( Press( document, Key.Down, KeyModifiers.Alt ) );
        Assert.True( Press( document, Key.B, command ) );
        Assert.True( Press( document, Key.S, command ) );
        Assert.False( Press( document, Key.F5 ) );
        Assert.Equal( [ "next", "bold", "save" ], started );

        started.Clear();
        choice.Focus();
        Press( choice, Key.Down, KeyModifiers.Alt );
        Assert.False( Press( choice, Key.B, command ) );
        Assert.Empty( started );

        outline.Focus();
        Assert.True( Press( outline, Key.F5 ) );
        Assert.Equal( [ "refresh" ], started );
        window.Close();
    }

    // #581 (TD-28), moved from StudioWindow. A floating tool keeps its plain keys; a source shortcut acts on the editor that has it. #63: beside a comparison the
    // window of a document leaves the key to its editor.
    [ AvaloniaFact( DisplayName = "Floating tools pass on command shortcuts and a source editor becomes active before its shortcut runs" ) ]
    public void RoutesToolAndSourceShortcuts()
    {
        List<string> started = [];
        WorkspaceShortcuts shortcuts = new( ShortcutRouter(), started.Add );
        var command = ShortcutConvention.Current.CommandKey;
        KeyEventArgs handled = new()
        {
            Key = Key.S,
            KeyModifiers = command,
            Handled = true
        };
        shortcuts.RunFromTool( handled );
        shortcuts.RunFromTool( new()
        {
            Key = Key.F6
        } );
        shortcuts.RunFromTool( new()
        {
            Key = Key.S,
            KeyModifiers = command | KeyModifiers.Alt
        } );
        Assert.Empty( started );
        KeyEventArgs save = new()
        {
            Key = Key.S,
            KeyModifiers = command
        };
        shortcuts.RunFromTool( save );
        Assert.True( save.Handled );

        TextBox editor = new();
        var entered = true;
        using ( shortcuts.AttachSource( editor, Enter ) )
        {
            Assert.True( Press( editor, Key.F12 ) );
            Assert.False( Press( editor, Key.F6 ) );
            entered = false;
            Assert.False( Press( editor, Key.F12 ) );
        }
        Press( editor, Key.F12 );
        Assert.Equal( [ "save", "enter", "declaration", "enter" ], started );
        return;

        bool Enter()
        {
            started.Add( "enter" );
            return entered;
        }
    }

    private static CommandRouter ShortcutRouter() => new( () => null,
        () =>
    [
        new( "next", "Next change", "Review", new( Key.Down, ShortcutKeys.Alt ) ),
        new( "bold", "Bold", "Text", new( Key.B, ShortcutKeys.Command ) ),
        new( "save", "Save", "Project", new( Key.S, ShortcutKeys.Command ) ),
        new( "help", "Help", "Workspace", new( Key.F6 ) ),
        new( "refresh", "Refresh", "Book", new( Key.F5, Scope: ShortcutScope.Explorer ) ),
        new( "declaration", "Open declaration", "Source", new( Key.F12, Scope: ShortcutScope.Source ) )
    ] );

    /// <summary>Whether the pressed key was handled.</summary>
    private static bool Press( Interactive target, Key key, KeyModifiers modifiers = KeyModifiers.None )
    {
        KeyEventArgs press = new()
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers
        };
        target.RaiseEvent( press );
        return press.Handled;
    }
}
