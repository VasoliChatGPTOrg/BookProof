using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Diagnostics;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.UI.Tests;

// #599 ("review docked Styles surface") and #467 (docked sources). The docked panes of the modules share how they read, list and start
// commands, so the shared package checks that contract once. Each module checks what its own pane shows.
public sealed class DockedPaneTests
{
    private const string Refused = "refused";

    /// <summary>The workspace of a pane. It refuses one command and keeps what the pane starts.</summary>
    private sealed class Workspace : IPaneHost
    {
        internal List<string> Started { get; } = [];

        internal List<Exception> Failures { get; } = [];

        public EventWork Events { get; }

        internal Workspace() => Events = new( Failures.Add );

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Task.CompletedTask;

        public bool Available( string command ) => command != Refused;

        public void StartCommand( string id ) => Started.Add( id );
    }

    /// <summary>A pane that lists the lines of a source.</summary>
    private sealed class LinesPane : DockedPane
    {
        private readonly ListBox _lines;
        private readonly Button _open;

        internal LinesPane( Workspace host, INameScope names ) : base( host, names, "Probe" )
        {
            _lines = Rows<string>( "Lines", 200, "Lines", ShowChosen, () => Start( Chosen ), Muted );
            _open = Action( "Open", "Open line", () => Start( Chosen ) );
            Content.Children.AddRange( [ _lines, _open ] );
            Offer( _open, null );
        }

        internal string[] Book { get; set; } = [ "one", "two", Refused ];

        /// <summary>What the pane did, a letter for each step: f follows the workspace, r reads its source.</summary>
        internal string Steps { get; private set; } = "";

        /// <summary>The rows the reader chose.</summary>
        internal List<string?> Choices { get; } = [];

        protected override object Source => Book;

        private string? Chosen => _lines.SelectedItem as string;

        protected override async Task ReadAsync()
        {
            Steps += "r";
            await Task.Yield();
            Show( _lines, Book, _lines.SelectedIndex );
        }

        protected override void Follow() => Steps += "f";

        internal void Again() => ReadAgain();

        private void ShowChosen()
        {
            Choices.Add( Chosen );
            Offer( _open, Chosen );
        }
    }

    /// <summary>Opens the pane in a window, inside the control that <paramref name="around"/> makes of it.</summary>
    private static ( Workspace Host, LinesPane Pane, PaneWindow Window ) Open( Func<Control, Control>? around = null )
    {
        Application.Current!.Styles.Add( new FluentTheme() );
        Workspace host = new();
        NameScope names = new();
        LinesPane pane = new( host, names );
        return ( host, pane, new( around?.Invoke( pane.Content ) ?? pane.Content, names, "Probe", host.Events.WhenIdle ) );
    }

    [ AvaloniaFact( DisplayName = "A docked pane reads only while it is shown and only a source that has changed, and leaves an unchanged list as it is" ) ]
    public async Task ReadsWhileShown()
    {
        var ( host, pane, window ) = Open();
        await host.Events.WhenIdle();
        Assert.Equal( ( "fr", 3 ), ( pane.Steps, window.Rows( "Lines" ).Length ) );
        pane.Refresh();
        await host.Events.WhenIdle();
        Assert.Equal( "frf", pane.Steps );

        // A reading that finds the same rows leaves the list, so its scroll position, its focus and the chosen row stay.
        var lines = window.Find<ListBox>( "Lines" );
        var rows = lines.ItemsSource;
        await window.ChooseAsync( "Lines", "two" );
        pane.Book = [ .. pane.Book ];
        pane.Refresh();
        await host.Events.WhenIdle();
        Assert.Equal( "frffr", pane.Steps );
        Assert.Same( rows, lines.ItemsSource );
        Assert.Equal( "two", lines.SelectedItem );

        // While the pane is hidden nothing is read. Shown again it follows what changed meanwhile, also when only a reset asked for it.
        window.Shown = false;
        pane.Book = [ "three" ];
        pane.Refresh();
        await host.Events.WhenIdle();
        Assert.Equal( ( "frffr", 3 ), ( pane.Steps, window.Rows( "Lines" ).Length ) );
        window.Shown = true;
        await host.Events.WhenIdle();
        Assert.Equal( "frffrfr", pane.Steps );
        Assert.Equal( [ "three" ], window.Rows( "Lines" ) );

        // The pane chooses among the rows it replaces by itself. Only the choice of the reader counts as one.
        Assert.Equal( ( "three", "two" ), ( window.Chosen( "Lines" ), Assert.Single( pane.Choices ) ) );
        window.Shown = false;
        pane.Again();
        Assert.Equal( "frffrfr", pane.Steps );
        window.Shown = true;
        await host.Events.WhenIdle();
        Assert.Equal( "frffrfrfr", pane.Steps );
        window.Dispose();
        Assert.Empty( host.Failures );
    }

    // #463 ("synchronize selection"). The caret and the other lists of a pane choose rows as well. The reader keeps the part of the pane they read.
    [ AvaloniaFact( DisplayName = "A row that is chosen from elsewhere is shown in its list without moving the pane, and the keyboard brings its row into view" ) ]
    public async Task KeepsThePaneInPlace()
    {
        var pane = new ScrollViewer
        {
            Height = 100
        };
        var ( host, lines, window ) = Open( content =>
        {
            pane.Content = content;
            return pane;
        } );
        await host.Events.WhenIdle();
        lines.Book = [ .. Enumerable.Range( 1, 40 ).Select( line => "line " + line ) ];
        lines.Refresh();
        await host.Events.WhenIdle();
        var list = window.Find<ListBox>( "Lines" );
        await window.ChooseAsync( "Lines", "line 30" );
        pane.UpdateLayout();
        Assert.True( list.Scroll!.Offset.Y > 0 && pane.Offset.Y == 0, $"The list is at {list.Scroll.Offset.Y} and the pane at {pane.Offset.Y}" );
        Assert.True( list.ContainerFromIndex( 29 )!.Focus( NavigationMethod.Tab ) );
        pane.UpdateLayout();
        Assert.True( pane.Offset.Y > 0, "The focused row is out of sight" );
        window.Dispose();
    }

    // #763 ("Exercise all 12 workspaces with keyboard and Narrator"). A pane reads again in the background. The row that had the focus left the window
    // with the old rows, so the next Tab started at the beginning of the window.
    [ AvaloniaFact( DisplayName = "The keyboard stays in a docked list while its rows are replaced, chooses none by itself and goes on beside a list that is empty now" ) ]
    public async Task KeepsTheKeyboard()
    {
        var ( host, pane, window ) = Open();
        await host.Events.WhenIdle();
        var lines = window.Find<ListBox>( "Lines" );
        FocusRow( 2, NavigationMethod.Tab );
        await ReadAsync( "one", "two", "three", "four" );
        Assert.Equal( ( 2, true, - 1 ), Focused() );

        // The chosen row comes before the place. A shorter list ends the place at its last row.
        await window.ChooseAsync( "Lines", "two" );
        FocusRow( 3, NavigationMethod.Tab );
        await ReadAsync( "zero", "one", "two", "three" );
        Assert.Equal( ( 1, true, 1 ), Focused() );
        lines.SelectedIndex = - 1;
        FocusRow( 3, NavigationMethod.Unspecified );
        await ReadAsync( "one" );
        Assert.Equal( ( 0, false, - 1 ), Focused() );

        // No row is left, so the button under the list takes the focus once it can be used.
        window.Find<Button>( "Open" ).IsEnabled = true;
        await ReadAsync();
        Assert.Same( window.Find<Button>( "Open" ), StudioControls.FocusedIn( lines ) );

        // A list that does not have the focus leaves it where it is.
        await ReadAsync( "one", "two" );
        Assert.Same( window.Find<Button>( "Open" ), StudioControls.FocusedIn( lines ) );
        window.Dispose();
        Assert.Empty( host.Failures );
        return;

        void FocusRow( int row, NavigationMethod method )
        {
            TopLevel.GetTopLevel( lines )!.UpdateLayout();
            Assert.True( lines.ContainerFromIndex( row )!.Focus( method ) );
        }

        async Task ReadAsync( params string[] rows )
        {
            pane.Book = rows;
            pane.Refresh();
            await host.Events.WhenIdle();
        }

        ( int Row, bool Ring, int Chosen ) Focused() => StudioControls.FocusedIn( lines ) is ListBoxItem row
            ? ( lines.IndexFromContainer( row ), row.Classes.Contains( ":focus-visible" ), lines.SelectedIndex )
            : ( - 2, false, lines.SelectedIndex );
    }

    // #463, #675. Exercise the row and the empty list area with one recognized mouse gesture each.
    [ AvaloniaFact( DisplayName = "A docked pane offers a command only for a chosen row that allows it, and a double click on that row starts it" ) ]
    public async Task OffersChosenRows()
    {
        var ( host, _, window ) = Open();
        await host.Events.WhenIdle();
        Assert.False( window.Enabled( "Open" ) );
        await window.ChooseAsync( "Lines", Refused );
        Assert.False( window.Enabled( "Open" ) );
        await window.ChooseAsync( "Lines", "one" );
        Assert.True( window.Enabled( "Open" ) );
        await window.PressAsync( "Open" );
        Assert.Equal( [ "one" ], host.Started );

        // The space under the rows belongs to the list as well. A double click there means none of them.
        var lines = window.Find<ListBox>( "Lines" );
        var view = TopLevel.GetTopLevel( lines )!;
        lines.MinHeight = 200;
        view.UpdateLayout();
        DoubleClick( lines.ContainerFromIndex( 1 )! );
        Assert.Equal( "two", window.Chosen( "Lines" ) );
        Assert.Equal( [ "one", "two" ], host.Started );
        DoubleClick( lines, lines.Bounds.Height - 4 );
        Assert.Equal( [ "one", "two" ], host.Started );
        window.Dispose();
        Assert.Empty( host.Failures );
        return;

        void DoubleClick( Control target, double? top = null )
        {
            var point = target.TranslatePoint( new( 10, top ?? target.Bounds.Height / 2 ), view )!.Value;
            // A busy runner can spend the double-click interval laying out the first selection.
            // Stop at the first gesture even if the command failed to start.
            var gestures = 0;
            lines.AddHandler( InputElement.DoubleTappedEvent, Count, RoutingStrategies.Bubble, true );
            for ( var click = 0; click < 20 && gestures == 0; click ++ )
            {
                view.MouseDown( point, MouseButton.Left );
                view.MouseUp( point, MouseButton.Left );
            }
            lines.RemoveHandler( InputElement.DoubleTappedEvent, Count );
            Assert.Equal( 1, gestures );
            return;

            void Count( object? sender, TappedEventArgs args ) => gestures ++;
        }
    }
}
