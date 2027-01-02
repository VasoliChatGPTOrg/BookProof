using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.Core;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

// #414 ("dockable, collapsible, searchable multi-level EPUB navigation tree", "expand/collapse/reveal current") and #436 ("Test ... scroll/keyboard/touch"). Beside the text a list goes to
// a row that is chosen; in front of the text it is a picker, so only Enter or a tap goes there and closes it.
public sealed partial class NavigationSuite
{
    [ AvaloniaFact( DisplayName = "The contents beside the text go to each row that the arrow keys reach and fold their branches with Left and Right" ) ]
    public async Task ReadsContentsByKeys()
    {
        using ContentsProbe probe = new( await LeveledSession(), "Start of" );
        var list = probe.List.List;
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], probe.Labels );
        Assert.Empty( probe.View.Opened );

        // Down in the filter goes to the list, and the list keeps the focus while the text follows it.
        probe.List.Filter.Focus();
        await probe.PressAsync( Key.Down );
        Assert.True( list.IsKeyboardFocusWithin );
        await probe.PressAsync( Key.Down, Key.Down );
        Assert.Equal( [ "first", "deep" ], probe.View.Opened.Select( jump => ( ( DocumentLocation ) jump.Target ).ElementId ) );
        Assert.True( list is { SelectedIndex: 2, IsKeyboardFocusWithin: true } );

        // Left goes to the entry above and then folds it; Right opens it and then goes to the first entry below it.
        await probe.PressAsync( Key.Left );
        Assert.Equal( 1, list.SelectedIndex );
        await probe.PressAsync( Key.Left );
        Assert.Equal( [ "One", "Same", "Same", "Two" ], probe.Labels );
        Assert.True( list is { SelectedIndex: 1, IsKeyboardFocusWithin: true } );
        await probe.PressAsync( Key.Right );
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], probe.Labels );
        await probe.PressAsync( Key.Right );
        Assert.Equal( 2, list.SelectedIndex );

        // Enter goes to the marked row once more, because the reader can have gone on from there.
        var jumps = probe.View.Opened.Count;
        await probe.PressAsync( Key.Enter );
        Assert.Equal( jumps + 1, probe.View.Opened.Count );
        Assert.True( probe.View.Opened[ ^ 1 ].Goes );
    }

    [ AvaloniaFact( DisplayName = "The contents beside the text fold and go back to a marked entry by touch, and their tools fold everything and find the current entry" ) ]
    public async Task ReadsContentsByTouch()
    {
        var session = await LeveledSession();
        using ContentsProbe probe = new( session, "Below it" );
        var list = probe.List;
        Assert.Equal( 2, list.List.SelectedIndex );
        await probe.TapAsync( probe.Marks.Single( mark => AutomationProperties.GetName( mark ) == ControlsText.Format( NavigationText.CollapseContentsEntry, "One" ) ) );
        Assert.Equal( [ "One", "Two" ], probe.Labels );
        // Folding is no jump, and the nearest entry that is left stands for the current one.
        Assert.Empty( probe.View.Opened );
        Assert.Equal( 0, list.List.SelectedIndex );
        await UseAsync( NavigationText.RevealCurrentContents );
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], probe.Labels );
        Assert.Equal( 2, list.List.SelectedIndex );

        await probe.TapAsync( probe.RowOf( 2 ) );
        Assert.Equal( [ "deep" ], probe.View.Opened.Select( jump => ( ( DocumentLocation ) jump.Target ).ElementId ) );
        await probe.TapAsync( probe.RowOf( 4 ) );
        Assert.Equal( "c.xhtml", session.Workspace.ActivePath );
        Assert.Equal( 2, probe.View.Opened.Count );

        await UseAsync( NavigationText.CollapseAllContents );
        Assert.Equal( [ "One", "Two" ], probe.Labels );
        // A filter shows its matches with what they stand under, whatever is folded, and has nothing to fold itself.
        Filter( "deep" );
        Assert.True( probe.Labels.SequenceEqual( [ "One", "Same", "Deep" ] ) && probe.Marks.Length == 0 );
        Filter( "nothing like it" );
        Assert.True( list.List.ItemCount == 0 && list.Body.Children[ 1 ] is TextBlock { IsVisible: true } note && note.Text == NavigationText.NoMatchingContents );
        // The current entry does not match the filter, so finding it ends the filter.
        await UseAsync( NavigationText.RevealCurrentContents );
        Assert.True( list.Filter.Text == "" && list.List.SelectedIndex == 1 && !list.Body.Children[ 1 ].IsVisible );
        await UseAsync( NavigationText.ExpandAllContents );
        Assert.Equal( 5, list.List.ItemCount );
        return;

        Task UseAsync( string title ) => probe.TapAsync( list.Heading.GetVisualDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == title ) );

        void Filter( string text )
        {
            list.Filter.Text = text;
            probe.Window.UpdateLayout();
        }
    }

    [ AvaloniaFact( DisplayName = "In front of the text the arrow keys only look for a place, and Enter, a tap or a click closes the contents and goes there" ) ]
    public async Task PicksFromContents()
    {
        var closed = 0;
        var session = await LeveledSession();
        using ContentsProbe probe = new( session, "Start of", () => closed ++ );
        var list = probe.List.List;
        probe.List.FocusEntry();
        await probe.PressAsync( Key.Down, Key.Down );
        Assert.True( list.SelectedIndex == 2 && probe.View.Opened.Count == 0 && closed == 0 );
        // Folding a branch keeps the row that was reached, not the one of the reading place.
        await probe.PressAsync( Key.Left, Key.Left );
        Assert.True( list.SelectedIndex == 1 && probe.Contents.Current == 0 && probe.Labels.SequenceEqual( [ "One", "Same", "Same", "Two" ] ) );
        await probe.PressAsync( Key.Down, Key.Enter );
        Assert.True( closed == 1 && ( ( DocumentLocation ) Assert.Single( probe.View.Opened ).Target ).ElementId == "second" );
        await probe.TapAsync( probe.RowOf( 3 ) );
        Assert.True( closed == 2 && session.Workspace.ActivePath == "c.xhtml" );
        // The mouse chooses with the release, so a press that leaves its row takes the choice back, and the fold of a branch is none.
        var row = probe.RowOf( 0 ).TranslatePoint( new( 200, 10 ), probe.Window )!.Value;
        probe.Window.MouseDown( row, MouseButton.Left );
        probe.Window.MouseUp( new( row.X, probe.Window.Height - 10 ), MouseButton.Left );
        await probe.TapAsync( probe.Marks[ 0 ] );
        Assert.True( closed == 2 && probe.Labels.SequenceEqual( [ "One", "Two" ] ) );
        probe.Window.MouseDown( row, MouseButton.Left );
        probe.Window.MouseUp( row, MouseButton.Left );
        await probe.SettleAsync();
        Assert.True( closed == 3 && session.Workspace.ActivePath == "a.xhtml" );
    }

    // #436: a flat table of contents has nothing to fold, so its rows keep the look that the approved pictures show.
    [ AvaloniaFact( DisplayName = "Contents without levels have no tools and no place for a mark in front of the rows" ) ]
    public async Task ShowsFlatContents()
    {
        EditingSession session = new();
        session.SetBook( Revision, await ChapterBook( ( "a.xhtml", "<h1>One</h1>" ), ( "b.xhtml", "<h1>Two</h1>" ) ) );
        session.Workspace.ActiveSide = Revision;
        session.Workspace.ActivePath = "a.xhtml";
        using ContentsProbe probe = new( session, "One" );
        Assert.True( probe.Contents is { HasLevels: false, FromHeadings: true } && probe.List.List.Items.OfType<ListBoxItem>().All( row => row.Content is TextBlock ) );
        Assert.DoesNotContain( probe.List.Heading.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible );
        Assert.Equal( [ "One", "Two" ], probe.Labels );
    }

    /// <summary>The contents in a window of their own, while the reader is at a text of the first document (#414).</summary>
    private sealed class ContentsProbe : IDisposable
    {
        public ContentsProbe( EditingSession session, string text, Action? close = null )
        {
            View = new( session );
            Contents = new( View, new( View ), _ =>
            {
            } );
            List = new( View, Contents, close );
            Contents.Changed += List.Show;
            View.ReadAt( "a.xhtml", text );
            Window = new()
            {
                Width = 320,
                Height = 480,
                Classes = { "studio" },
                Styles =
                {
                    new FluentTheme(), new StudioPalette(), new StudioMetrics(), new NavigationModule().CreateStyles()
                },
                Content = new DockPanel
                {
                    Children = { List.Heading, List.Body }
                }
            };
            DockPanel.SetDock( List.Heading, Dock.Top );
            // The rows take their size from the styles of the window.
            Window.Show();
            Window.UpdateLayout();
            Contents.Refresh();
            Window.UpdateLayout();
        }

        public BookView View { get; }

        public ReadingContents Contents { get; }

        public ContentsList List { get; }

        public Window Window { get; }

        public string[] Labels => [ .. List.List.Items.OfType<ListBoxItem>().Select( row => ( ( ContentsTarget ) row.Tag! ).Label ) ];

        public Button[] Marks => [ .. List.List.GetVisualDescendants().OfType<Button>().Where( mark => mark.IsEffectivelyVisible ) ];

        public ListBoxItem RowOf( int row ) => ( ListBoxItem ) List.List.Items[ row ]!;

        public async Task PressAsync( params Key[] keys )
        {
            foreach ( var key in keys )
            {
                Window.KeyPress( key, RawInputModifiers.None, PhysicalKey.None, null );
                Window.KeyRelease( key, RawInputModifiers.None, PhysicalKey.None, null );
                await SettleAsync();
            }
        }

        public async Task TapAsync( Control target )
        {
            // A row carries its text at the right of the place where a branch has its mark.
            FingerGestures.Tap( Window, target.TranslatePoint( new( target.Bounds.Width * ( target is ListBoxItem ? 0.75 : 0.5 ), target.Bounds.Height / 2 ), Window )!.Value );
            await SettleAsync();
        }

        public async Task SettleAsync()
        {
            await View.Events.WhenIdle();
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
        }

        public void Dispose()
        {
            Window.Close();
            View.Dispose();
        }
    }
}
