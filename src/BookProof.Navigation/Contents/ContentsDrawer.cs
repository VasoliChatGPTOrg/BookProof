using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// The contents at the edge of the clean screen (#414), which hides the panels. The drawer stands in front of the book, so the text does not move. The choice of an entry closes
/// it, and so do Escape and a press outside it, which does what it always does.
/// </summary>
public sealed class ContentsDrawer
{
    private readonly Control _window;
    private readonly IBookNavigationHost _host;
    private readonly ReadingContents _contents;
    private InputElement? _focused;

    /// <param name="window">The control that shows the drawer, whose keys and presses close it.</param>
    /// <param name="host">What the contents need of the window.</param>
    /// <param name="contents">The contents that every view of the window shows.</param>
    public ContentsDrawer( Control window, IBookNavigationHost host, ReadingContents contents )
    {
        ( _window, _host, _contents ) = ( window, host, contents );
        window.AddHandler( InputElement.KeyDownEvent, CloseOnEscape, RoutingStrategies.Tunnel );
        window.AddHandler( InputElement.PointerPressedEvent, CloseOnPress, RoutingStrategies.Tunnel, true );
    }

    /// <summary>The contents that are shown now. They are made anew for each opening, so a closed drawer follows nothing.</summary>
    public ContentsView? View { get; private set; }

    /// <summary>The drawer itself while it is open.</summary>
    public Border? Shown { get; private set; }

    /// <summary>Opens the drawer in front of what a grid shows, or closes it.</summary>
    public void Toggle( Grid place )
    {
        if ( Shown is not null )
        {
            Close();
            return;
        }

        Button close = new()
        {
            Content = Glyph( "close" ),
            Classes = { StudioClasses.Command, StudioClasses.IconCommand }
        };
        Describe( close, ControlsText.CloseDialog );
        close.Click += ( _, _ ) => Close();
        _focused = TopLevel.GetTopLevel( _window )?.FocusManager.GetFocusedElement() as InputElement;
        View = new( _host, _contents, Close );
        Shown = new()
        {
            Child = View.Build( close ),
            Classes = { StudioClasses.ContentsDrawer }
        };
        place.Children.Add( Shown );
        _contents.Changed += View.Show;
        View.Show();
        View.Entries.FocusEntry( FocusMethod( _focused ) );
    }

    /// <summary>The focus that the drawer had goes back where it came from.</summary>
    public void Close()
    {
        if ( ( Shown, View ) is not ( { } shown, { } view ) )
            return;
        var focused = shown.IsKeyboardFocusWithin ? _focused : null;
        _contents.Changed -= view.Show;
        ( ( Panel ) shown.Parent! ).Children.Remove( shown );
        ( Shown, View, _focused ) = ( null, null, null );
        focused?.Focus();
    }

    private void CloseOnEscape( object? sender, KeyEventArgs e )
    {
        if ( Shown is null || e.Key != Key.Escape )
            return;
        Close();
        e.Handled = true;
    }

    private void CloseOnPress( object? sender, PointerPressedEventArgs e )
    {
        if ( Shown is not { } shown || e.Source is not Visual pressed || pressed.GetSelfAndVisualAncestors().Contains( shown ) )
            return;
        // The button that opened the drawer closes it with its own command.
        if ( pressed.FindAncestorOfType<Button>( true )?.Tag is not BookNavigationCommands.Book )
        {
            Close();
        }
    }
}
