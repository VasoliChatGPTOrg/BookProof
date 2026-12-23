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
        var session = await LeveledSession();
        using BookView view = new( session );
        ReadingContents contents = new( view, new( view ) );
        ContentsList list = new( view, contents );
        contents.Changed += list.Show;
        view.Scroll( new( Paragraph( session, "a.xhtml", "Start of" ) ) );
        var window = ShowContents( list );
        contents.Refresh();
        window.UpdateLayout();
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], Labels( list ) );
        Assert.Empty( view.Opened );

        // Down in the filter goes to the list, and the list keeps the focus while the text follows it.
        list.Filter.Focus();
        await PressAsync( window, view, Key.Down );
        Assert.True( list.List.IsKeyboardFocusWithin );
        await PressAsync( window, view, Key.Down, Key.Down );
        Assert.Equal( [ "first", "deep" ], view.Opened.Select( jump => ( ( DocumentLocation ) jump.Target ).ElementId ) );
        Assert.True( list.List is { SelectedIndex: 2, IsKeyboardFocusWithin: true } );

        // Left goes to the entry above and then folds it; Right opens it and then goes to the first entry below it.
        await PressAsync( window, view, Key.Left );
        Assert.Equal( 1, list.List.SelectedIndex );
        await PressAsync( window, view, Key.Left );
        Assert.Equal( [ "One", "Same", "Same", "Two" ], Labels( list ) );
        Assert.True( list.List is { SelectedIndex: 1, IsKeyboardFocusWithin: true } );
        await PressAsync( window, view, Key.Right );
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], Labels( list ) );
        await PressAsync( window, view, Key.Right );
        Assert.Equal( 2, list.List.SelectedIndex );

        // Enter goes to the marked row once more, because the reader can have gone on from there.
        var jumps = view.Opened.Count;
        await PressAsync( window, view, Key.Enter );
        Assert.Equal( jumps + 1, view.Opened.Count );
        Assert.True( view.Opened[ ^ 1 ].Goes );
        window.Close();
    }

    [ AvaloniaFact( DisplayName = "The contents beside the text fold and go back to a marked entry by touch, and their tools fold everything and find the current entry" ) ]
    public async Task ReadsContentsByTouch()
    {
        var session = await LeveledSession();
        using BookView view = new( session );
        ReadingContents contents = new( view, new( view ) );
        ContentsList list = new( view, contents );
        contents.Changed += list.Show;
        view.Scroll( new( Paragraph( session, "a.xhtml", "Below it" ) ) );
        var window = ShowContents( list );
        contents.Refresh();
        window.UpdateLayout();
        Assert.Equal( 2, list.List.SelectedIndex );
        await TapAsync( window, view, Marks( list ).Single( mark => AutomationProperties.GetName( mark ) == ControlsText.Format( NavigationText.CollapseContentsEntry, "One" ) ) );
        Assert.Equal( [ "One", "Two" ], Labels( list ) );
        // Folding is no jump, and the nearest entry that is left stands for the current one.
        Assert.Empty( view.Opened );
        Assert.Equal( 0, list.List.SelectedIndex );
        await TapAsync( window, view, Tool( NavigationText.RevealCurrentContents ) );
        Assert.Equal( [ "One", "Same", "Deep", "Same", "Two" ], Labels( list ) );
        Assert.Equal( 2, list.List.SelectedIndex );

        await TapAsync( window, view, RowOf( list, 2 ) );
        Assert.Equal( [ "deep" ], view.Opened.Select( jump => ( ( DocumentLocation ) jump.Target ).ElementId ) );
        await TapAsync( window, view, RowOf( list, 4 ) );
        Assert.Equal( "c.xhtml", session.Workspace.ActivePath );
        Assert.Equal( 2, view.Opened.Count );

        await TapAsync( window, view, Tool( NavigationText.CollapseAllContents ) );
        Assert.Equal( [ "One", "Two" ], Labels( list ) );
        // A filter shows its matches with what they stand under, whatever is folded, and has nothing to fold itself.
        Filter( "deep" );
        Assert.True( Labels( list ).SequenceEqual( [ "One", "Same", "Deep" ] ) && !Marks( list ).Any() );
        Filter( "nothing like it" );
        Assert.True( list.List.ItemCount == 0 && list.Body.Children[ 1 ] is TextBlock { IsVisible: true } note && note.Text == NavigationText.NoMatchingContents );
        // The current entry does not match the filter, so finding it ends the filter.
        await TapAsync( window, view, Tool( NavigationText.RevealCurrentContents ) );
        Assert.True( list.Filter.Text == "" && list.List.SelectedIndex == 1 && !list.Body.Children[ 1 ].IsVisible );
        await TapAsync( window, view, Tool( NavigationText.ExpandAllContents ) );
        Assert.Equal( 5, list.List.ItemCount );
        window.Close();
        return;

        Button Tool( string title ) => list.Heading.GetVisualDescendants().OfType<Button>().Single( button => AutomationProperties.GetName( button ) == title );

        void Filter( string text )
        {
            list.Filter.Text = text;
            window.UpdateLayout();
        }
    }

    [ AvaloniaFact( DisplayName = "In front of the text the arrow keys only look for a place, and Enter, a tap or a click closes the contents and goes there" ) ]
    public async Task PicksFromContents()
    {
        var session = await LeveledSession();
        using BookView view = new( session );
        ReadingContents contents = new( view, new( view ) );
        var closed = 0;
        ContentsList list = new( view, contents, () => closed ++ );
        contents.Changed += list.Show;
        view.Scroll( new( Paragraph( session, "a.xhtml", "Start of" ) ) );
        var window = ShowContents( list );
        contents.Refresh();
        window.UpdateLayout();
        list.FocusEntry();
        await PressAsync( window, view, Key.Down, Key.Down );
        Assert.True( list.List.SelectedIndex == 2 && view.Opened.Count == 0 && closed == 0 );
        // Folding a branch keeps the row that was reached, not the one of the reading place.
        await PressAsync( window, view, Key.Left, Key.Left );
        Assert.True( list.List.SelectedIndex == 1 && contents.Current == 0 && Labels( list ).SequenceEqual( [ "One", "Same", "Same", "Two" ] ) );
        await PressAsync( window, view, Key.Down, Key.Enter );
        Assert.True( closed == 1 && ( ( DocumentLocation ) Assert.Single( view.Opened ).Target ).ElementId == "second" );
        await TapAsync( window, view, RowOf( list, 3 ) );
        Assert.True( closed == 2 && session.Workspace.ActivePath == "c.xhtml" );
        // The mouse chooses with the release, so a press that leaves its row takes the choice back, and the fold of a branch is none.
        var row = RowOf( list, 0 ).TranslatePoint( new( 200, 10 ), window )!.Value;
        window.MouseDown( row, MouseButton.Left );
        window.MouseUp( new( row.X, window.Height - 10 ), MouseButton.Left );
        await TapAsync( window, view, Marks( list )[ 0 ] );
        Assert.True( closed == 2 && Labels( list ).SequenceEqual( [ "One", "Two" ] ) );
        window.MouseDown( row, MouseButton.Left );
        window.MouseUp( row, MouseButton.Left );
        await SettleAsync( window, view );
        Assert.True( closed == 3 && session.Workspace.ActivePath == "a.xhtml" );
        window.Close();
    }

    // #436: a flat table of contents has nothing to fold, so its rows keep the look that the approved pictures show.
    [ AvaloniaFact( DisplayName = "Contents without levels have no tools and no place for a mark in front of the rows" ) ]
    public async Task ShowsFlatContents()
    {
        EditingSession session = new();
        session.SetBook( Revision, await ChapterBook( ( "a.xhtml", "<h1>One</h1>" ), ( "b.xhtml", "<h1>Two</h1>" ) ) );
        session.Workspace.ActiveSide = Revision;
        session.Workspace.ActivePath = "a.xhtml";
        using BookView view = new( session );
        ReadingContents contents = new( view, new( view ) );
        ContentsList list = new( view, contents );
        contents.Changed += list.Show;
        var window = ShowContents( list );
        contents.Refresh();
        window.UpdateLayout();
        Assert.True( contents is { HasLevels: false, FromHeadings: true } && list.List.Items.OfType<ListBoxItem>().All( row => row.Content is TextBlock ) );
        Assert.DoesNotContain( list.Heading.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible );
        Assert.Equal( [ "One", "Two" ], Labels( list ) );
        window.Close();
    }

    private static Window ShowContents( ContentsList list )
    {
        Window window = new()
        {
            Width = 320,
            Height = 480,
            Classes = { "studio" },
            Styles = { new FluentTheme(), new StudioPalette(), new StudioMetrics(), new NavigationModule().CreateStyles() },
            Content = new DockPanel
            {
                Children = { list.Heading, list.Body }
            }
        };
        DockPanel.SetDock( list.Heading, Dock.Top );
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static string[] Labels( ContentsList list ) => [ .. list.List.Items.OfType<ListBoxItem>().Select( row => ( ( ContentsTarget ) row.Tag! ).Label ) ];

    private static Button[] Marks( ContentsList list ) => [ .. list.List.GetVisualDescendants().OfType<Button>().Where( mark => mark.IsEffectivelyVisible ) ];

    private static ListBoxItem RowOf( ContentsList list, int row ) => ( ListBoxItem ) list.List.Items[ row ]!;

    private static async Task PressAsync( Window window, BookView view, params Key[] keys )
    {
        foreach ( var key in keys )
        {
            window.KeyPress( key, RawInputModifiers.None, PhysicalKey.None, null );
            window.KeyRelease( key, RawInputModifiers.None, PhysicalKey.None, null );
            await SettleAsync( window, view );
        }
    }

    private static async Task TapAsync( Window window, BookView view, Control target )
    {
        // A row carries its text at the right of the place where a branch has its mark.
        FingerGestures.Tap( window, target.TranslatePoint( new( target.Bounds.Width * ( target is ListBoxItem ? 0.75 : 0.5 ), target.Bounds.Height / 2 ), window )!.Value );
        await SettleAsync( window, view );
    }

    private static async Task SettleAsync( Window window, BookView view )
    {
        await view.Events.WhenIdle();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
