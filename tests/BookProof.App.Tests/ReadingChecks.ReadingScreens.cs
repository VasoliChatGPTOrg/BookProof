using System.Globalization;
using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    // #434 ("Preserve semantic anchor, reading direction, progress and viewport across resize, font, zoom", "no clipping", "exact position") and #414 ("adjacent
    // screen-height reading columns", "keyboard/touch page/column navigation"). A turn by the height of the viewport lost the first lines of the next band, which
    // began higher than that, and a zoom could leave the band half above the viewport with the columns beside the reader's paragraph cut.
    [ AvaloniaFact( DisplayName = "Turning the screens of reading columns shows every paragraph whole and once, and a zoom, a resize or a taller picture keeps the reader's whole band" ) ]
    public void ReadingTurnsWholeBands()
    {
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 90 ) ) );
        var revision = Snapshot( studio.Session.Project.After! );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 2 );
        List<double> screens = [ probe.Top ];
        List<int> read = [ .. probe.Whole() ];
        while ( Turns( studio, probe, "read-next-screen" ) )
        {
            Assert.True( probe.Cut().Length == 0, $"Screen {screens.Count + 1} cuts the paragraphs {string.Join( ", ", probe.Cut() )}" );
            screens.Add( probe.Top );
            read.AddRange( probe.Whole() );
        }

        Assert.True( screens.Count > 3 && studio.GlobalStatus.Text == ReadingText.ReadAtLastChapter );
        Assert.Equal( Enumerable.Range( 0, probe.Blocks().Count ), read );
        foreach ( var screen in screens.AsEnumerable().Reverse().Skip( 1 ) )
        {
            Assert.True( Turns( studio, probe, "read-previous-screen" ) );
            Assert.Equal( screen, probe.Top );
        }

        Assert.True( !Turns( studio, probe, "read-previous-screen" ) && studio.GlobalStatus.Text == ReadingText.ReadAtFirstChapter );

        // The page keys do the same while the page has the focus.
        Assert.True( EditableDesignParagraph.DisplayOf( probe.Blocks()[ 0 ] )!.Focus() );
        PressKey( studio, probe, Key.PageDown, PhysicalKey.PageDown );
        PressKey( studio, probe, Key.PageDown, PhysicalKey.PageDown );
        Assert.Equal( screens[ 2 ], probe.Top );
        PressKey( studio, probe, Key.PageUp, PhysicalKey.PageUp );
        Assert.Equal( screens[ 1 ], probe.Top );

        // The paragraph that began the band stays in the band that the viewport shows, and the band stays whole.
        var place = probe.Whole()[ 0 ];
        foreach ( var scale in new[] { 140m, 80m, 100m } )
        {
            Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = scale;
            CheckBand( $"a zoom to {scale} %" );
        }

        ResizeStudio( studio, 1100 );
        CheckBand( "a narrower window" );
        studio.Height -= 160;
        CheckBand( "a lower window" );

        // A picture that arrives above moves the text of the whole chapter.
        probe.Blocks()[ 1 ].MinHeight = 300;
        CheckBand( "a taller block above" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) );
        CloseFollowingBook( studio );
        return;

        void CheckBand( string change )
        {
            probe.Settle();
            Assert.True( probe.Cut().Length == 0 && probe.Whole().Contains( place ),
                $"After {change} the screen shows {string.Join( ", ", probe.Whole() )} and cuts {string.Join( ", ", probe.Cut() )}, while the reader was at {place}" );
        }
    }

    // #434 ("exact position") and #414 ("Test large books"). A long chapter estimates the paragraphs outside the viewport, and their measured heights move the bands.
    [ AvaloniaFact( DisplayName = "Turning the screens of a long chapter skips no paragraph while estimated heights become measured ones" ) ]
    public void ReadingTurnsLongChapters()
    {
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 400 ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 3 );
        Assert.True( probe.Flow.DeferredBlocks.Count > 300 );
        var last = 0;
        var screens = 0;
        do
        {
            screens ++;
            int[] shown = [ .. probe.Whole().Select( index => ( ( DocumentLocation ) probe.Blocks()[ index ].Tag! ).BlockIndex!.Value + 1 ) ];
            Assert.True( probe.Cut().Length == 0 && shown[ 0 ] <= last + 1 && shown[ ^ 1 ] > last,
                $"Screen {screens} shows the paragraphs {shown[ 0 ]} to {shown[ ^ 1 ]} after {last} and cuts {probe.Cut().Length}" );
            last = shown[ ^ 1 ];
        }
        while ( Turns( studio, probe, "read-next-screen" ) );

        Assert.True( last == 400 && screens > 8, $"{screens} screens ended with paragraph {last}" );
        CloseFollowingBook( studio );
    }

    // #434 ("test long paragraphs", "no clipping"). One column has no bands, and its paragraphs can be longer than the screen.
    [ AvaloniaFact( DisplayName = "Turning the screens of one column begins every screen with a whole line and loses no line of a paragraph longer than the screen" ) ]
    public void ReadingTurnsWholeLines()
    {
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 4 ) + "<p>" + string.Concat( Enumerable.Repeat( "A paragraph that is longer than the screen goes on and on. ", 160 ) )
            + "</p>" + Paragraphs( "", 6, 12 ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        var lines = probe.Lines();
        Assert.Contains( probe.Blocks(), block => block.Bounds.Height > probe.Scroll.Viewport.Height );
        HashSet<( double, double )> read = [ .. Shown() ];
        var turns = 0;
        while ( Turns( studio, probe, "read-next-screen" ) )
        {
            turns ++;
            read.UnionWith( Shown() );
        }

        Assert.True( turns > 2 && read.Count == lines.Length, $"{turns} turns showed {read.Count} of {lines.Length} lines whole" );
        Assert.True( Turns( studio, probe, "read-previous-screen" ) && !lines.Any( line => line.Top < probe.Top - 1 && line.Bottom > probe.Top + 1 ), "Going back began with half a line" );
        CloseFollowingBook( studio );
        return;

        IEnumerable<( double, double )> Shown() => lines.Where( line => line.Top >= probe.Top - 1 && line.Bottom <= probe.Bottom + 1 );
    }

    // #414 ("optionally break the next column/reading segment at source page boundaries, but default markers do not interrupt reflow"); the V17 mock-up offers it "at
    // source markers (column mode)" only.
    [ AvaloniaFact( DisplayName = "Source pages begin a column on the reader's choice only, the choice is kept with the reading preferences, and one column has nothing to break" ) ]
    public void ReadingBreaksAtSourcePages()
    {
        const string marker = "<span epub:type='pagebreak' role='doc-pagebreak' id='p{0}' aria-label='{0}'></span>";
        var studio = OpenRevisionSource( Chapter( Paragraphs( "", 1, 9 ) + "<p>" + string.Format( CultureInfo.InvariantCulture, marker, 7 ) + "The seventh page begins here.</p>"
            + Paragraphs( "", 11, 14 ) + "<p>The eighth page " + string.Format( CultureInfo.InvariantCulture, marker, 8 ) + "begins here.</p>" + Paragraphs( "", 16, 40 ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 1 );
        Assert.True( studio.SearchCommandsFor( "reading-break-at-pages" ).Single( match => match.Id == "reading-break-at-pages" ).DisabledReason == ReadingText.ReadingBreaksNeedColumns );
        var column = probe.Blocks().Select( probe.Placed ).ToArray();
        probe.Choose( 2 );
        Assert.True( probe.Flow.PrintedMarks.Count == 2 && !probe.Flow.PrintedMarks.Any( OpensColumn ), "A source page interrupted the columns without being asked to" );

        Execute( studio, "reading-break-at-pages" );
        probe.Settle();
        Assert.True( probe.Flow.PrintedMarks.Count == 2 && probe.Flow.PrintedMarks.All( OpensColumn ), "A source page does not begin a column" );
        Assert.True( studio.Commands[ "reading-break-at-pages" ].OfType<ToggleButton>().All( toggle => toggle.IsChecked == true ) );
        probe.CheckLayout();
        SaveCapture( studio, "reading-columns-source-pages.png" );

        // The settings keep the choice, and one column reads as it did before.
        ReadingPreferences? kept = null;
        studio.DialogAnswers.Reading = ( current, _ ) =>
        {
            kept = current;
            return Task.FromResult<ReadingPreferences?>( null );
        };
        Execute( studio, "reading-settings" );
        Assert.True( kept is { BreakAtPages: true, Columns: 2 } );
        probe.Choose( 1 );
        Assert.Equal( column, probe.Blocks().Select( probe.Placed ) );
        CloseFollowingBook( studio );
        return;

        // The first item of a column stands a whole number of screens under the first item of the chapter.
        bool OpensColumn( PrintedPageMark mark ) =>
            Math.Abs( Math.IEEERemainder( probe.Placed( mark.Item ).Top - probe.Flow.FirstTextBounds.Top, probe.Scroll.Viewport.Height ) ) < 1;
    }

    // #414 ("transient toolbar with pen/note/navigation and clear exit", "previous/next chapter distinct from previous/next heading and screen") and #434 ("Clean mode
    // hides chrome", "actual book-wide responsive columns"). The whole book is one text, and a chapter that is shown alone is followed by the next one. Neither needs
    // a list of chapters on the screen.
    [ AvaloniaFact( DisplayName = "The clean screen turns its pages with the bar and the page keys, through the whole book, across chapters shown alone and from an open paragraph" ) ]
    public void CleanScreenTurnsPages()
    {
        var studio = OpenTwoChapterRevision( Chapter( Paragraphs( "first", 1, 60 ) ), Chapter( Paragraphs( "second", 1, 60 ) ) );
        ReadingColumnsProbe probe = new( studio );
        probe.Open( 2 );
        Execute( studio, "read-first", "reading-clean" );
        probe.Settle();
        var bar = studio.GetVisualDescendants().OfType<Border>().Single( border => border.Classes.Contains( StudioClasses.CleanReadingBar ) && border.IsEffectivelyVisible );
        var next = bar.GetVisualDescendants().OfType<Button>().Single( tool => tool.Tag is "read-next-screen" );
        var at = next.TranslatePoint( new( next.Bounds.Width / 2, next.Bounds.Height / 2 ), studio )!.Value;
        studio.MouseMove( at );
        ClickAt( studio, at );
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
        var second = probe.Top;
        Assert.True( second > 0 && probe.Cut().Length == 0, "The bar did not turn the page" );

        // The keys go on from there, whatever has the focus: the button of the bar, or a paragraph that a click opened for typing.
        PressKey( studio, probe, Key.PageDown, PhysicalKey.PageDown );
        Assert.True( probe.Top > second );
        ClickDesignText( studio, EditableDesignParagraph.DisplayOf( probe.Blocks()[ probe.Whole()[ 0 ] ] )!, "The reader follows" );
        probe.Settle();
        Assert.True( studio.FocusManager.GetFocusedElement() is TextBox );
        PressKey( studio, probe, Key.PageUp, PhysicalKey.PageUp );
        Assert.Equal( second, probe.Top );

        // The whole book is one text: its pages go on into the second chapter and end with it.
        List<double> screens = [ probe.Top ];
        do
        {
            PressKey( studio, probe, Key.PageDown, PhysicalKey.PageDown );
            screens.Add( probe.Top );
        }
        while ( screens[ ^ 1 ] > screens[ ^ 2 ] );
        Assert.True( probe.Blocks().Count == 120 && probe.Whole().Contains( 119 ) && studio.GlobalStatus.Text == ReadingText.ReadAtLastChapter, "The pages did not end with the book" );

        Execute( studio, "current-html", "read-first" );
        probe.Settle();
        Assert.True( studio is { CleanReading: true, State.ActivePath: "book.xhtml" } && probe.Blocks().Count == 60 && probe.Top == 0 );
        for ( var turn = 0; turn < 40 && studio.State.ActivePath == "book.xhtml"; turn ++ )
        {
            PressKey( studio, probe, Key.PageDown, PhysicalKey.PageDown );
        }

        Assert.True( studio is { CleanReading: true, State.ActivePath: "second.xhtml" } && probe.Top == 0, $"The next chapter did not begin at its top: {studio.State.ActivePath}, {probe.Top}" );
        PressKey( studio, probe, Key.PageUp, PhysicalKey.PageUp );
        Assert.True( studio.State.ActivePath == "book.xhtml" && probe.Whole().Contains( probe.Blocks().Count - 1 ) && probe.Cut().Length == 0, "Going back did not show the end of the chapter before" );
        CloseFollowingBook( studio );
    }

    /// <summary>Paragraphs of one to four lines.</summary>
    private static string Paragraphs( string chapter, int first, int last ) => string.Concat( Enumerable.Range( first, last - first + 1 ).Select( number =>
        $"<p>Paragraph {number} {chapter}. {string.Concat( Enumerable.Repeat( "The reader follows this sentence across the columns. ", 1 + number * 7 % 5 ) )}</p>" ) );

    /// <summary>Turns a screen by its command; false when the viewport stays where it is.</summary>
    private static bool Turns( StudioWindow studio, ReadingColumnsProbe probe, string command )
    {
        var before = probe.Top;
        Execute( studio, command );
        probe.Settle();
        return !LayoutValue.Unchanged( before, probe.Top );
    }

    private static void PressKey( StudioWindow studio, ReadingColumnsProbe probe, Key key, PhysicalKey physical )
    {
        KeyStroke( studio, key, RawInputModifiers.None, physical, null );
        Pump( studio.WhenIdleAsync() );
        probe.Settle();
    }
}
