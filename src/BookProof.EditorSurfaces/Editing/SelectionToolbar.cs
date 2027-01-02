using System.Collections.Immutable;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>What the toolbar beside selected text needs of the window that shows the text.</summary>
public interface ISelectionToolbarHost
{
    WorkspaceState State { get; }

    /// <summary>The source range of the selected text; null for a caret, for a PDF page, and while a command runs or the pointer draws.</summary>
    ( int Start, int End )? SelectedText { get; }

    /// <summary>The commands of the toolbar in their order.</summary>
    ImmutableArray<string> Offered { get; }

    /// <summary>Whether the command can run on the selected text now.</summary>
    bool Offers( string command );

    /// <summary>A button of the command with the name, the picture, the tip and the state that it has in the ribbon.</summary>
    Control Button( string command );

    /// <summary>Shows the view over the first line of a source range, without taking the focus, until the range means something else.</summary>
    void ShowAbove( DialogView view, ( int Start, int End ) range );
}

/// <summary>
/// Shows frequent commands over text that was just selected with the mouse or a pen (#748). A finger keeps its own gestures, and the keyboard has the
/// same commands in the ribbon and as shortcuts, so neither of them opens the toolbar. It never takes the focus or the selection.
/// </summary>
public sealed class SelectionToolbar( ISelectionToolbarHost host )
{
    public const string Command = "mini-toolbar";

    private readonly Dictionary<string, Control> _buttons = [];
    private readonly StackPanel _row = new()
    {
        Classes = { StudioClasses.SelectionToolbar }
    };
    private ( int Start, int End )? _before;
    private bool _kept;

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Command, nameof( DocumentSurfacesText.MiniToolbar ), "edit" )
    ];

    public void Register<T>( CommandRegistry<T> router, Action close ) where T : ICommandDeclaration => router.Register( Command, () =>
    {
        host.State.HideSelectionToolbar = !host.State.HideSelectionToolbar;
        close();
    } );

    /// <summary>Follows the pointer in the documents. The selection is read after the editors have handled the release.</summary>
    public void Attach( Control documents )
    {
        documents.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => _before = host.SelectedText, RoutingStrategies.Tunnel, true );
        documents.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => _kept = host.SelectedText == _before, RoutingStrategies.Bubble, true );
        documents.AddHandler( InputElement.PointerReleasedEvent, ShowAfterRelease, RoutingStrategies.Bubble, true );
    }

    private void ShowAfterRelease( object? sender, PointerReleasedEventArgs args )
    {
        if ( args is { InitialPressMouseButton: MouseButton.Left, Pointer.Type: not PointerType.Touch } )
        {
            Dispatcher.UIThread.Post( Show, DispatcherPriority.Background );
        }
    }

    private void Show()
    {
        // A press on a scroll bar or a pane header leaves the selection as it was. A press on the text starts a new one, also when it ends the same.
        if ( host.State.HideSelectionToolbar || host.SelectedText is not { } range || _kept && range == _before )
            return;
        string[] offered = [ .. host.Offered.Where( host.Offers ) ];
        if ( offered.Length == 0 )
            return;
        // The buttons stay registered with the window, so they are made once and move from one view to the next.
        ( _row.Parent as SelectionToolbarView )?.Content = null;
        _row.Children.Clear();
        foreach ( var command in offered )
        {
            if ( !_buttons.TryGetValue( command, out var button ) )
            {
                _buttons[ command ] = button = host.Button( command );
            }
            _row.Children.Add( button );
        }
        host.ShowAbove( new SelectionToolbarView( _row ), range );
    }

    private sealed class SelectionToolbarView : DialogView
    {
        internal SelectionToolbarView( Control commands )
        {
            Title = DocumentSurfacesText.MiniToolbar;
            Classes.Add( StudioClasses.SelectionToolbar );
            AutomationProperties.SetName( this, Title );
            Content = commands;
        }
    }
}
