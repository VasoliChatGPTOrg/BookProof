using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

// #414 (V15-READER-05): "dockable, collapsible, searchable multi-level EPUB navigation tree", "Current location breadcrumb, direct chapter/section picker, previous/next chapter distinct from
// previous/next heading and screen, back/forward navigation history, expand/collapse/reveal current, preserve selection and scroll on reflow. Exact fragment navigation even when two headings are
// visible in the same screen. Adaptive drawer on tablets/phones, no permanent panel in clean mode". #436 names the cases: "duplicate titles, missing anchors, three+ levels, scroll/keyboard/touch".
public sealed partial class ReadingChecks
{
    private const int Opening = 0;
    private const int Ford = 2;
    private const int Stones = 3;
    private const int Bank = 4;
    private const int Camp = 5;
    private const int Lost = 6;

    // The whole book of the Reading workspace stayed where it was when a chapter was opened that the contents name without an anchor, and "Next chapter" then counted from the chapter that was
    // still on the screen.
    [ AvaloniaFact( DisplayName = "Going to a chapter shows its beginning in the whole book, in one column and in several, and the next one goes on from there" ) ]
    public void ChaptersOpenAtTheirBeginning()
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        foreach ( var columns in new[] { 1, 2 } )
        {
            probe.Open( columns );
            Execute( studio, "read-first" );
            GoTo( "read-next-chapter", "second.xhtml" );
            GoTo( "read-next-chapter", "third.xhtml" );
            Execute( studio, "read-next-chapter" );
            Assert.True( studio.State.ActivePath == "third.xhtml" && studio.GlobalStatus.Text == ReadingText.ReadAtLastChapter );
            GoTo( "read-previous-chapter", "second.xhtml" );
            GoTo( "read-previous-chapter", "book.xhtml" );
        }

        CloseFollowingBook( studio );
        return;

        void GoTo( string command, string path )
        {
            Execute( studio, command );
            probe.Settle();
            CheckChapterShown( studio, probe, path );
        }
    }

    [ AvaloniaFact( DisplayName = "An entry of the contents shows its exact place and stays marked through a zoom, and the mark follows the reading when it goes on" ) ]
    public void ContentsFollowTheReading()
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var breadcrumb = Find<TextBlock>( studio, "StudioContentsBreadcrumb" );
        // The ford and the remarks below it stand on one screen, and both remarks have the same title.
        ( int Entry, string Id, string Path )[] chosen = [ ( Ford, "ford", "The crossing › The ford" ),
            ( Stones, "stones", "The crossing › The ford › Remarks" ),
            ( Camp, "camp", "The crossing › The far bank › Remarks" ) ];
        foreach ( var ( entry, id, path ) in chosen )
        {
            Choose( studio, probe, entry );
            CheckMarked( entry, id, path );
            foreach ( var zoom in new[] { 130, 100 } )
            {
                studio.ZoomSlider.Value = zoom;
                Execute( studio, "zoom-active" );
                probe.Settle();
                CheckMarked( entry, id, path );
            }
        }

        // An entry whose place is missing still opens its chapter, and it stays marked there.
        Choose( studio, probe, Lost );
        Assert.True( list.SelectedIndex == Lost && studio.State.ActivePath == "second.xhtml" );

        // The wheel ends the stay at the chosen place: the mark goes with the text that is being read, forwards and backwards.
        Choose( studio, probe, Ford );
        Wheel( - 3, () => probe.Top > Top( "bank" ) );
        Assert.Equal( Bank, list.SelectedIndex );
        Assert.Equal( "The crossing › The far bank", breadcrumb.Text );
        Wheel( 3, () => probe.Top < Top( "stones" ) && probe.Top > Top( "ford" ) );
        Assert.Equal( Ford, list.SelectedIndex );
        CloseFollowingBook( studio );
        return;

        double Top( string id ) => probe.Placed( RevisionDesignParagraph( studio, id ) ).Top;

        void CheckMarked( int entry, string id, string path ) => Assert.True( list.SelectedIndex == entry && breadcrumb.Text == path && Math.Abs( Top( id ) - probe.Top ) < 2,
            $"{id} begins at {Top( id )}, the view at {probe.Top}, entry {list.SelectedIndex} is marked, and the breadcrumb is {breadcrumb.Text}" );

        void Wheel( int lines, Func<bool> reached )
        {
            var middle = probe.Scroll.TranslatePoint( new( probe.Scroll.Bounds.Width / 2, probe.Scroll.Bounds.Height / 2 ), studio )!.Value;
            for ( var turn = 0; turn < 200 && !reached(); turn ++ )
            {
                studio.MouseWheel( middle, new( 0, lines ) );
                probe.Settle();
            }

            Assert.True( reached() );
            Pump( studio.WhenIdleAsync() );
            Pump( studio.PositionStatusTask );
        }
    }

    // Each jump filled the list anew, so the second arrow key went to the text, and in Code an entry with an anchor opened its chapter without moving the caret there.
    [ AvaloniaTheory( DisplayName = "The arrow keys go from entry to entry of the contents while the text follows" ) ]
    [ InlineData( "view-design" ) ]
    [ InlineData( "view-code" ) ]
    public void ContentsKeysGoOn( string view )
    {
        var studio = OpenRevision( ChaptersBook() );
        // Every document keeps the view that it was last shown in.
        foreach ( var document in new[] { "second.xhtml", "book.xhtml" } )
        {
            studio.ActivateBookSource( BookSide.Revision, document );
            Execute( studio, view );
        }

        Execute( studio, "book-contents" );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        ( int Entry, string Title )[] rows = [ ( 1, "The crossing" ), ( Ford, "The ford" ), ( Stones, "Remarks" ), ( Bank, "The far bank" ) ];
        foreach ( var ( entry, title ) in rows )
        {
            KeyStroke( studio, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
            Pump( studio.WhenIdleAsync() );
            Assert.True( list.SelectedIndex == entry && list.IsKeyboardFocusWithin && studio.State.ActivePath == "second.xhtml", $"{title}: entry {list.SelectedIndex} of {studio.State.ActivePath} is marked" );
            if ( view != "view-code" || entry == 1 )
                continue;
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Assert.StartsWith( title + "</h", code.Text[ code.CaretOffset .. ], StringComparison.Ordinal );
        }

        studio.CloseTestSession();
    }

    [ AvaloniaTheory( DisplayName = "The heading commands go from heading to heading through the chapters, and Back shows the very lines that a jump left" ) ]
    [ InlineData( 1 ) ]
    [ InlineData( 2 ) ]
    public void HeadingsAndHistory( int columns )
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        probe.Open( columns );
        Run( "read-next-screen" );
        Run( "read-next-screen" );
        var left = probe.Top;
        foreach ( var entry in new[] { 1, Ford, Stones, Bank } )
        {
            Run( "read-next-heading" );
            Assert.True( list.SelectedIndex == entry && studio.State.ActivePath == "second.xhtml", $"Next heading went to entry {list.SelectedIndex} of {studio.State.ActivePath} and not to {entry}" );
        }

        // Reading goes on from the heading, and a turn of the page is no jump.
        Run( "read-next-screen" );
        var further = probe.Top;
        Run( "read-previous-heading" );
        Assert.Equal( Bank, list.SelectedIndex );
        Run( "contents-back" );
        Assert.Equal( further, probe.Top, 1.0 );
        foreach ( var entry in new[] { Stones, Ford, 1 } )
        {
            Run( "contents-back" );
            Assert.Equal( entry, list.SelectedIndex );
        }

        Run( "contents-back" );
        Assert.Equal( left, probe.Top, 1.0 );
        Assert.Equal( Opening, list.SelectedIndex );
        Assert.Equal( NavigationText.NoEarlierContentsPlace, studio.CommandUnavailable( "contents-back" ) );
        Run( "contents-forward" );
        Assert.Equal( 1, list.SelectedIndex );
        CloseFollowingBook( studio );
        return;

        void Run( string command )
        {
            Execute( studio, command );
            probe.Settle();
        }
    }

    [ AvaloniaFact( DisplayName = "An entry that leads into a paragraph longer than the screen shows the line of its place" ) ]
    public void ContentsLeadIntoALongParagraph()
    {
        const string contents = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc' id='contents'><ol>"
            + "<li><a href='book.xhtml'>Opening</a><ol><li><a href='book.xhtml#middle'>The middle</a></li></ol></li><li><a href='second.xhtml'>Closing</a></li></ol></nav></body></html>";
        var sentences = string.Concat( Enumerable.Repeat( "A paragraph that is longer than the screen goes on and on. ", 160 ) );
        var studio = OpenRevision( Completed( WithNavigationAsync( TwoChapterBook( "<h1>Opening</h1><p>" + sentences + "<span id='middle'>Halfway</span> " + sentences + "</p>", "<h1>Closing</h1>" ), contents ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        Choose( studio, probe, 1 );
        var paragraph = EditableDesignParagraph.DisplayOf( probe.Blocks()[ 1 ] )!;
        var line = DesignTextPoint( studio, paragraph, "Halfway" ).Y - probe.Scroll.TranslatePoint( default, studio )!.Value.Y;
        Assert.True( probe.Placed( probe.Blocks()[ 1 ] ).Height > 2 * probe.Scroll.Viewport.Height && line > 0 && line < probe.Scroll.Viewport.Height / 2,
            $"The place stands at {line} of {probe.Scroll.Viewport.Height}" );
        CloseFollowingBook( studio );
    }

    [ AvaloniaFact( DisplayName = "The picker of the Reading ribbon names the section that is being read and opens the contents in front of the text" ) ]
    public void ContentsPicker()
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( StudioClasses.ContentsPicker ) );
        Assert.Equal( "Opening", Named() );
        var width = picker.Bounds.Width;
        var flyout = ( ContentsFlyout ) picker.Flyout!;
        ClickAt( studio, picker.TranslatePoint( new( picker.Bounds.Width / 2, picker.Bounds.Height / 2 ), studio )!.Value );
        probe.Settle();
        var list = ListOf( flyout );
        // The mouse opened the contents, so the row that has the focus shows no ring.
        Assert.True( flyout.IsOpen && list is { IsKeyboardFocusWithin: true, SelectedIndex: Opening } && !Ringed( list ) );

        // The arrow keys only look for the section, and Enter goes there.
        var top = probe.Top;
        for ( var row = 0; row < Bank; row ++ )
        {
            KeyStroke( TopLevel.GetTopLevel( list )!, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
        }

        Assert.True( probe.Top == top && flyout.IsOpen );
        KeyStroke( TopLevel.GetTopLevel( list )!, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
        Assert.False( flyout.IsOpen );
        Assert.Equal( probe.Placed( RevisionDesignParagraph( studio, "bank" ) ).Top, probe.Top, 1.0 );
        Assert.True( Named() == "The far bank" && picker.Bounds.Width == width, $"The picker names {Named()} and is {picker.Bounds.Width} wide instead of {width}" );
        Assert.Equal( Bank, Find<ListBox>( studio, "StudioContentsList" ).SelectedIndex );

        // The keyboard opens them as well, and then the ring shows where it is.
        Find<Button>( studio, "StudioApplicationMenu" ).Focus();
        picker.Focus( NavigationMethod.Tab );
        KeyStroke( studio, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null );
        probe.Settle();
        list = ListOf( flyout );
        Assert.True( list is { IsKeyboardFocusWithin: true, SelectedIndex: Bank } && Ringed( list ) );
        flyout.Hide();
        CloseFollowingBook( studio );
        return;

        string? Named() => picker.GetVisualDescendants().OfType<TextBlock>().First( text => text.IsEffectivelyVisible ).Text;

        static bool Ringed( ListBox entries ) => ( ( ListBoxItem ) entries.SelectedItem! ).Classes.Contains( ":focus-visible" );
    }

    [ AvaloniaFact( DisplayName = "The clean screen opens the contents in front of the book, and a chosen section closes them without bringing a panel back" ) ]
    public void CleanScreenContents()
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        Execute( studio, "reading-clean" );
        probe.Settle();
        var text = probe.Scroll.TranslatePoint( default, studio );
        var list = Open();
        Assert.True( list.IsKeyboardFocusWithin && !Find<ListBox>( studio, "StudioContentsList" ).IsEffectivelyVisible && probe.Scroll.TranslatePoint( default, studio ) == text );
        var row = ( ListBoxItem ) list.Items[ Camp ]!;
        ClickAt( studio, row.TranslatePoint( new( row.Bounds.Width * 0.75, row.Bounds.Height / 2 ), studio )!.Value );
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
        Assert.True( studio is { CleanReading: true, CleanContents.Shown: null } );
        Assert.Equal( probe.Placed( RevisionDesignParagraph( studio, "camp" ) ).Top, probe.Top, 1.0 );

        // Escape closes the contents and only then leaves the clean screen.
        Open();
        Press( Key.Escape, PhysicalKey.Escape );
        Assert.True( studio is { CleanReading: true, CleanContents.Shown: null } );

        // The same button closes them, and so does a press on the page, which still reaches the page. A press on their own edge does not.
        // The Structure page has a Contents button as well (#709). While that page is closed, the button belongs to no window.
        var button = studio.Commands[ "book-contents" ].Single( control => control.IsEffectivelyVisible && TopLevel.GetTopLevel( control ) is not null );
        var bar = button.TranslatePoint( new( button.Bounds.Width / 2, button.Bounds.Height / 2 ), studio )!.Value;
        ClickAt( studio, bar );
        var shown = studio.CleanContents.Shown!;
        ClickAt( studio, shown.TranslatePoint( new( 3, shown.Bounds.Height / 2 ), studio )!.Value );
        Assert.Same( shown, studio.CleanContents.Shown );
        ClickAt( studio, bar );
        Assert.Null( studio.CleanContents.Shown );
        Open();
        var pressed = 0;
        probe.Scroll.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => pressed ++, RoutingStrategies.Tunnel );
        ClickAt( studio, probe.Scroll.TranslatePoint( new( probe.Scroll.Bounds.Width * 0.75, probe.Scroll.Bounds.Height / 2 ), studio )!.Value );
        Assert.True( studio.CleanContents.Shown is null && pressed == 1, $"The page took {pressed} presses" );

        // The contents do not outlive the clean screen.
        Open();
        Execute( studio, "reading-clean" );
        Assert.True( studio is { CleanReading: false, CleanContents.Shown: null } );
        CloseFollowingBook( studio );
        return;

        ListBox Open()
        {
            Execute( studio, "book-contents" );
            probe.Settle();
            return studio.CleanContents.View!.Entries.List;
        }

        void Press( Key key, PhysicalKey physical )
        {
            KeyStroke( studio, key, RawInputModifiers.None, physical, null );
            Pump( studio.WhenIdleAsync() );
        }
    }

    // #414. A person approves the looks: the contents with levels beside the text, a folded branch, the picker of the Reading ribbon and the contents of the clean screen.
    internal void CaptureReadingContents( GuiCaptureReport report )
    {
        var studio = OpenRevision( ChaptersBook() );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        Execute( studio, "book-contents" );
        Choose( studio, probe, Stones );
        CapturePane( report, studio, "reading-contents" );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( StudioClasses.ContentsPicker ) );
        var flyout = ( ContentsFlyout ) picker.Flyout!;
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            flyout.ShowAt( picker );
            probe.Settle();
            report.Add( TopLevel.GetTopLevel( ListOf( flyout ) )!, "reading-contents-picker-" + theme, "popup-or-dialog", theme );
            flyout.Hide();
        }

        Execute( studio, "reading-clean", "book-contents" );
        CapturePane( report, studio, "reading-contents-clean" );
    }

    private static ListBox ListOf( ContentsFlyout flyout ) => ( ( Control ) flyout.Content! ).GetLogicalDescendants().OfType<ListBox>().Single();

    private static void Choose( StudioWindow studio, ReadingColumnsProbe probe, int entry )
    {
        Find<ListBox>( studio, "StudioContentsList" ).SelectedIndex = entry;
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
    }

    /// <summary>The beginning of a chapter stands at the top of the viewport, below the line that names the chapter, or on the last screen of the book.</summary>
    private static void CheckChapterShown( StudioWindow studio, ReadingColumnsProbe probe, string path )
    {
        var beginning = probe.Blocks().FirstOrDefault( block => ( ( DocumentLocation ) block.Tag! ).Path == path );
        Assert.True( beginning is not null, $"Nothing of {path} is near the viewport from {probe.Top} to {probe.Bottom} with {studio.State.ActivePath} active" );
        var first = probe.Placed( beginning );
        var atEnd = probe.Top >= probe.Scroll.Extent.Height - probe.Scroll.Viewport.Height - 1;
        var limit = probe.Scroll.Viewport.Height / ( atEnd || probe.Columns().Length > 1 ? 1 : 4 );
        Assert.True( studio.State.ActivePath == path && first.Top >= probe.Top && first.Top < probe.Top + limit,
            $"{path} begins at {first.Top}, and the view shows {probe.Top} to {probe.Bottom} with {studio.State.ActivePath} active" );
    }

    /// <summary>Three chapters with three levels of contents, a title that is used twice and an entry whose place is missing. The last chapter is shorter than a screen.</summary>
    private Book ChaptersBook()
    {
        const string contents = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc' id='contents'><ol>"
            + "<li><a href='book.xhtml'>Opening</a></li>"
            + "<li><a href='second.xhtml'>The crossing</a><ol><li><a href='second.xhtml#ford'>The ford</a><ol><li><a href='second.xhtml#stones'>Remarks</a></li></ol></li>"
            + "<li><a href='second.xhtml#bank'>The far bank</a><ol><li><a href='second.xhtml#camp'>Remarks</a></li><li><a href='second.xhtml#gone'>The lost place</a></li></ol></li></ol></li>"
            + "<li><a href='third.xhtml'>Closing</a></li></ol></nav></body></html>";
        var book = TwoChapterBook( "<h1>Opening</h1>" + Paragraphs( "first", 1, 60 ),
            "<h1>The crossing</h1>" + Paragraphs( "second", 1, 20 ) + "<h2 id='ford'>The ford</h2>" + Paragraphs( "ford", 1, 2 ) + "<h3 id='stones'>Remarks</h3>" + Paragraphs( "stones", 1, 20 )
            + "<h2 id='bank'>The far bank</h2>" + Paragraphs( "bank", 1, 20 ) + "<h3 id='camp'>Remarks</h3>" + Paragraphs( "camp", 1, 20 ) );
        AddSpineDocument( book, "third", "third.xhtml", Chapter( "<h1>Closing</h1><p>The end.</p>" ) );
        return Completed( WithNavigationAsync( book, contents ) );
    }
}
