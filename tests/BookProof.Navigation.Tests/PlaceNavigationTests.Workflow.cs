using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class PlaceNavigationTests
{
    // #581 and #675, run 2485. The window forwards the original key before a search field has focus.
    [ AvaloniaFact ]
    public void EscapeClosesThePaletteWithoutFocus()
    {
        using DialogView view = new SearchPalette( _ => [] );
        var closes = 0;
        view.CloseRequested += _ => closes ++;
        var escape = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Escape
        };
        view.HandleKeyDown( escape );
        Assert.True( escape.Handled );
        Assert.Equal( 1, closes );
    }

    // #223 (84bf36b9) and #581. The chosen command runs once the palette closed, unless it is refused by then or the workspace
    // closed meanwhile. A command that shows the source leaves the caret there.
    [ AvaloniaFact( DisplayName = "Search Everywhere runs the chosen command only in a workspace that still accepts it" ) ]
    public async Task RunsTheChosenCommand()
    {
        var host = new Host();
        SearchEverywhereWorkflow search = new( host, null, [] );
        await Choose( "save", "save" );
        await Choose( "view-code", "view-code", "focus source" );
        await Choose( "view-split", "view-split", "focus source" );
        await Choose( null );
        host.Refused = "save";
        await Choose( "save", "refused save" );
        host.Refused = null;
        host.WhileShown = () => host.Closed = true;
        await Choose( "save" );
        return;

        async Task Choose( string? command, params string[] shown )
        {
            host.Choice = command;
            await search.ShowAsync( SearchCategory.Actions );
            Assert.Null( search.Palette );
            Assert.Equal( shown, host.Shown() );
        }
    }

    // #223 (84bf36b9), #640 and #581. One workspace shows one palette, and none over a command that still runs.
    [ AvaloniaFact( DisplayName = "Search Everywhere opens no second palette and none while a command runs" ) ]
    public async Task ShowsOnePalette()
    {
        var host = new Host();
        SearchEverywhereWorkflow search = new( host, host.SearchAsync, [ SearchCategory.All, SearchCategory.Changes ] );
        SearchPalette? shown = null;
        host.WhileShown = () =>
        {
            Assert.Null( shown );
            shown = search.Palette;
            Assert.True( search.ShowAsync( SearchCategory.All ).IsCompletedSuccessfully );
            Assert.Same( shown, search.Palette );
        };
        await search.ShowAsync( SearchCategory.Changes );
        Assert.True( shown is { Category: SearchCategory.Changes, Categories.ItemCount: 2 } );
        host.CommandExecuting = true;
        await search.ShowAsync( SearchCategory.All );
        Assert.Null( search.Palette );
    }

    // #647 and #581. A chosen place opens through the navigation of the document that supplied it.
    [ AvaloniaFact( DisplayName = "Search Everywhere opens the chosen place" ) ]
    public async Task OpensTheChosenPlace()
    {
        var host = new Host();
        host.Choice = new PlaceMatch( SearchCategory.Changes, "match", "", host.Row );
        await new SearchEverywhereWorkflow( host, host.SearchAsync, [ SearchCategory.All ] ).ShowAsync( SearchCategory.All );
        Assert.Same( host.Row, host.Selected );
        Assert.Empty( host.Shown() );
    }

    // #223 (84bf36b9), #646. The two search commands belong to the palette and differ only in the category that they open.
    [ AvaloniaTheory( DisplayName = "Each search command opens the palette on its category" ) ]
    [ InlineData( SearchShortcuts.Commands, SearchCategory.Actions ) ]
    [ InlineData( SearchShortcuts.Everywhere, SearchCategory.All ) ]
    public async Task RegistersSearchCommands( string command, SearchCategory category )
    {
        var host = new Host();
        SearchEverywhereWorkflow search = new( host, host.SearchAsync, [ SearchCategory.All, SearchCategory.Actions ] );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        search.Register( router );
        SearchCategory? opened = null;
        host.WhileShown = () => opened = search.Palette!.Category;
        Assert.Null( await router.ExecuteAsync( command ) );
        Assert.Equal( category, opened );
    }

    // #223 (84bf36b9), #684 and #581. The shortcut opens the commands and two isolated Shift taps open everything.
    [ AvaloniaFact( DisplayName = "The search keys open the palette from any control of the workspace" ) ]
    public void AttachesSearchKeys()
    {
        var field = new TextBox();
        var workspace = new Border
        {
            Child = field
        };
        List<string> opened = [];
        SearchShortcuts.Attach( workspace, TimeSpan.FromHours( 1 ), e => e.Key == Key.F1 ? SearchShortcuts.Commands : null, opened.Add );
        Assert.True( Press( InputElement.KeyDownEvent, Key.F1 ) );
        Assert.Equal( [ SearchShortcuts.Commands ], opened );
        Tap( Key.LeftShift );
        Tap( Key.A );
        Tap( Key.LeftShift );
        Assert.Single( opened );
        Tap( Key.LeftShift );
        Assert.Equal( [ SearchShortcuts.Commands, SearchShortcuts.Everywhere ], opened );
        return;

        void Tap( Key key )
        {
            Assert.False( Press( InputElement.KeyDownEvent, key ) );
            Press( InputElement.KeyUpEvent, key );
        }

        bool Press( RoutedEvent<KeyEventArgs> kind, Key key )
        {
            KeyEventArgs input = new()
            {
                RoutedEvent = kind,
                Key = key
            };
            field.RaiseEvent( input );
            return input.Handled;
        }
    }

    private sealed partial class Host
    {
        private readonly List<string> _log = [];

        public bool Closed { get; set; }

        public bool CommandExecuting { get; set; }

        internal object? Choice { get; set; }

        internal string? Refused { get; set; }

        internal Action? WhileShown { get; set; }

        /// <summary>What the workspace did since the last call.</summary>
        internal string[] Shown()
        {
            string[] shown = [ .. _log ];
            _log.Clear();
            return shown;
        }

        public IReadOnlyList<CommandMatch> SearchCommands( string query ) => [];

        public Task<T> ShowAsync<T>( DialogView view )
        {
            WhileShown?.Invoke();
            return Task.FromResult( ( T ) Choice! );
        }

        public bool CommandRefused( string id )
        {
            if ( id != Refused )
                return false;
            _log.Add( "refused " + id );
            return true;
        }

        public Task ExecuteAsync( string id )
        {
            _log.Add( id );
            return Task.CompletedTask;
        }

        public void FocusSource() => _log.Add( "focus source" );
    }
}
