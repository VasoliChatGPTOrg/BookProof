using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.UI.Diagnostics;
using Xunit;
using NavigationRules = Vipl.BookProof.Navigation.ContentsNavigation;

namespace Vipl.BookProof.Navigation.Tests;

// #414 (V15-READER-05: "Current location breadcrumb, direct chapter/section picker, previous/next chapter distinct from previous/next heading and screen, back/forward
// navigation history, expand/collapse/reveal current, preserve selection and scroll on reflow") and #436 ("Test duplicate titles, missing anchors, three+ levels").
// The state that the book panel, the picker and the clean screen share is checked here without a window.
public sealed partial class NavigationSuite
{
    private const string Continuation = "continuation.xhtml";
    private const string Levels = "<h1>One</h1><p>Start of the first chapter</p><h2 id='first'>Same</h2><p>First part</p><h3 id='deep'>Deep</h3><p>Below it</p><h2 id='second'>Same</h2><p>Second part</p>";

    // #436 ("history back/forward") and #414 ("preserve selection and scroll"): Back leads to the place that was really left, which is seldom the one that a jump led to.
    [ Fact( DisplayName = "The history keeps the place that the reader left instead of the one that the last jump led to" ) ]
    public void KeepsTheLeftPlace()
    {
        NavigationHistory<string> history = new();
        history.Leave( "start" );
        Assert.True( history is { Count: 1, Current: "start", CanGoBack: false, CanGoForward: false } );
        history.Visit( "chapter" );
        history.Leave( "read on" );
        history.Visit( "note" );
        Assert.True( history.Count == 3 && history.Back() == "read on" && history.Back() == "start" );
        // Reading on at an earlier place does not drop the places ahead of it.
        history.Leave( "near the start" );
        Assert.True( history is { Count: 3, Current: "near the start" } && history.Forward() == "read on" );
        // Reading back to the place before leaves one place and not two equal ones.
        history.Leave( "near the start" );
        Assert.True( history is { Count: 2, Current: "near the start", CanGoBack: false } && history.Forward() == "note" );
    }

    // #414 ("expand/collapse") and #436 ("Test duplicate titles ... three+ levels"). #365 keeps documents apart from entries, so a document without one belongs to the entry before it.
    [ Fact( DisplayName = "Folded branches hide what stands below them, and a place belongs to the last entry that begins before it" ) ]
    public void FoldsBranches()
    {
        ImmutableArray<ContentsEntry> entries = [
            new( "One", "a.xhtml", null, 0 ),
            new( "Same", "a.xhtml", "first", 1 ),
            new( "Deep", "a.xhtml", "deep", 2 ),
            new( "Same", "a.xhtml", "second", 1 ),
            new( "Two", "c.xhtml", null, 0 )
        ];
        Assert.Equal( [ 0, 1 ], Enumerable.Range( 0, entries.Length ).Where( index => NavigationRules.HasBranch( entries, index ) ) );
        Assert.Equal( [ 0, 1, 2, 3, 4 ], NavigationRules.Open( entries, _ => false ) );
        Assert.Equal( [ 0, 1, 3, 4 ], NavigationRules.Open( entries, index => index == 1 ) );
        Assert.Equal( [ 0, 4 ], NavigationRules.Open( entries, index => index <= 1 ) );

        // The contents can name the places of a chapter in another order than the chapter has them, and one of them can be missing.
        int?[] starts = [ 0, 5, null, 2, 0 ];
        Assert.Equal( [ 0, 0, 3, 3, 3, 1 ],
            Enumerable.Range( 0, 6 ).Select( place => NavigationRules.Current( entries, "a.xhtml", place, index => starts[ index ] ) ) );

        string[] documents = [ "cover.xhtml", "a.xhtml", "b.xhtml", "c.xhtml" ];
        Assert.Equal( [ - 1, 3, 4, - 1 ],
            new[] { "cover.xhtml", "b.xhtml", "end.xhtml", "notes.xhtml" }.Select( path => NavigationRules.Before( entries, [ .. documents, "end.xhtml" ], path ) ) );
    }

    // #414 ("back/forward navigation history", "preserve selection and scroll"). Only a jump that the view shows is a place in the history.
    [ Fact( DisplayName = "Back returns to the exact viewport that a jump left, and jumps that fail or are overtaken leave the history as it was" ) ]
    public async Task ReturnsToTheViewport()
    {
        var ( _, session ) = await ContentsSession();
        using BookView view = new( session );
        ReadingHistory history = new( view );
        var arrivals = 0;
        history.Arrived += () => arrivals ++;
        DocumentLocation section = new( Revision, "b.xhtml", "section" );
        DocumentLocation detail = new( Revision, "a.xhtml", "detail" );
        ReadingPosition start = new( new( Revision, "a.xhtml" ), 0.25 );
        ReadingPosition further = new( section, 0.5 );
        view.Scroll( start );
        Assert.True( history.Unavailable( true ) == NavigationText.NoEarlierContentsPlace && history.Unavailable( false ) == NavigationText.NoLaterContentsPlace );

        view.Arrival = _ => Task.FromResult( false );
        await history.GoAsync( section );
        Assert.True( history.Unavailable( true ) is not null && arrivals == 0, "A jump that did not arrive is in the history" );

        // The second jump overtakes the first one, which still ends in its own time.
        TaskCompletionSource<bool> slow = new();
        view.Arrival = _ => slow.Task;
        var overtaken = history.GoAsync( detail );
        view.Arrival = _ => Task.FromResult( true );
        await history.GoAsync( section );
        slow.SetResult( true );
        await overtaken;
        Assert.True( arrivals == 1 && history.Unavailable( true ) is null );

        // Reading on moves the place that Forward returns to; the place that a jump led to stays when the reader has not moved.
        view.Scroll( further );
        await history.StepAsync( true );
        Assert.Equal( ( start, true ), view.Opened[ ^ 1 ] );
        await history.StepAsync( false );
        Assert.Equal( ( further, true ), view.Opened[ ^ 1 ] );
        await history.GoAsync( detail, goes: false );
        Assert.Equal( ( detail, false ), view.Opened[ ^ 1 ] );
        await history.GoAsync( section );
        await history.StepAsync( true );
        Assert.Equal( ( detail, true ), view.Opened[ ^ 1 ] );

        // A step that does not arrive keeps the position, so the same step is offered again.
        view.Arrival = _ => Task.FromResult( false );
        await history.StepAsync( true );
        view.Arrival = _ => Task.FromResult( true );
        await history.StepAsync( true );
        Assert.Equal( ( further, true ), view.Opened[ ^ 1 ] );
        history.Clear();
        Assert.True( history.Unavailable( true ) is not null && history.Unavailable( false ) is not null );
    }

    // #414 ("back/forward navigation history"): a reader presses Back several times without waiting for each chapter to open.
    [ Fact( DisplayName = "Steps that follow each other quickly go on from where the earlier one leads" ) ]
    public async Task StepsQuickly()
    {
        var ( _, session ) = await ContentsSession();
        using BookView view = new( session );
        ReadingHistory history = new( view );
        view.Scroll( new( new( Revision, "a.xhtml" ) ) );
        DocumentLocation[] places = [ new( Revision, "a.xhtml", "detail" ), new( Revision, "b.xhtml" ), new( Revision, "b.xhtml", "section" ) ];
        foreach ( var place in places )
        {
            await history.GoAsync( place );
        }

        TaskCompletionSource<bool> slow = new();
        view.Arrival = _ => slow.Task;
        var first = history.StepAsync( true );
        var second = history.StepAsync( true );
        slow.SetResult( true );
        await Task.WhenAll( first, second );
        Assert.Equal( places[ 0 ], view.Opened[ ^ 1 ].Target );
        await history.StepAsync( false );
        Assert.Equal( places[ 1 ], view.Opened[ ^ 1 ].Target );
    }

    // #414 ("Current location breadcrumb", "expand/collapse/reveal current") and #436 ("Test duplicate titles, missing anchors, three+ levels"). The bodies differ from the entries on
    // purpose: the second document of the chapter has no entry of its own.
    [ AvaloniaFact( DisplayName = "The contents follow the reading place through duplicate titles and unlisted documents and keep the folded branches while the book is edited" ) ]
    public async Task FollowsTheReadingPlace()
    {
        var session = await LeveledSession();
        using BookView view = new( session );
        ReadingContents contents = new( view, new( view ), _ =>
        {
        } );
        view.ReadAt( "a.xhtml", "Second part" );
        contents.Refresh();
        Assert.True( contents is { HasLevels: true, FromHeadings: false, Side: Revision, Targets.Length: 5 } );
        Assert.Equal( [ "One", "Same" ], contents.CurrentPath );
        Assert.Equal( 3, contents.Current );
        CheckFollows( view, contents, "a.xhtml", "First part", 1 );
        CheckFollows( view, contents, Continuation, "goes on", 3 );

        // Reading on leaves a folded branch folded, and a list marks the nearest entry that it shows.
        contents.Fold( 0, true );
        contents.Follow();
        Assert.Equal( [ 0, 4 ], contents.Shown( null ) );
        Assert.Equal( 0, contents.Visible( contents.Current, contents.Shown( null ) ) );
        Assert.True( contents.Row( 0, true ).Folded == true && contents.Row( 0, false ).Folded is null && contents.Row( 4, true ).Folded is null );
        // An edit that moves the headings keeps the branch folded, and the filter shows its matches in spite of it.
        var buffer = session.Open( Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Start of", "The very start of", StringComparison.Ordinal ) );
        contents.Refresh();
        Assert.Equal( [ 0, 4 ], contents.Shown( null ) );
        Assert.Equal( [ 0, 1, 2 ], contents.Shown( "deep" ) );
        contents.RevealCurrent();
        Assert.Equal( [ 0, 1, 2, 3, 4 ], contents.Shown( null ) );
        contents.FoldAll( true );
        Assert.Equal( [ 0, 4 ], contents.Shown( "" ) );

        // Another book begins without the folds, the mark and the history of this one.
        buffer.Discard();
        session.SetBook( Revision, await ContentsBook( ContentsNavigation ) );
        view.Scroll( new( new( Revision, "a.xhtml" ) ) );
        contents.Refresh();
        Assert.Equal( [ 0, 1, 2 ], contents.Shown( null ) );
    }

    // #414 ("Exact fragment navigation even when two headings are visible in the same screen") and #436 ("Preserve current selection across reflow even when multiple headings visible").
    [ AvaloniaFact( DisplayName = "The chosen entry stays marked while the reader stays at its place, a jump opens the branches above it and a refused one returns the mark" ) ]
    public async Task KeepsTheChosenEntry()
    {
        // Two entries lead to one place, as a part and its first chapter often do.
        var session = await LeveledSession( "<li><a href='c.xhtml'>Part</a><ol><li><a href='c.xhtml'>Two</a></li></ol></li>" );
        using BookView view = new( session );
        ReadingHistory history = new( view );
        ReadingContents contents = new( view, history, _ =>
        {
        } );
        view.ReadAt( "a.xhtml", "Start of" );
        contents.Refresh();
        contents.FoldAll( true );
        await contents.GoAsync( contents.Targets[ 5 ] );
        Assert.Equal( 5, contents.Current );
        Assert.Equal( [ "Part", "Two" ], contents.CurrentPath );
        contents.Refresh();
        Assert.Equal( 5, contents.Current );
        Assert.Equal( [ 0, 4, 5 ], contents.Shown( null ) );

        // The step back leads to where the reader was, and a note opens the branches above its section like any other jump.
        await history.StepAsync( true );
        Assert.Equal( 0, contents.Current );
        await history.GoAsync( new DocumentLocation( Revision, "a.xhtml", "deep" ), goes: false );
        Assert.Equal( 2, contents.Current );
        Assert.Equal( [ 0, 1, 2, 3, 4, 5 ], contents.Shown( null ) );

        view.Arrival = _ => throw new InvalidOperationException( "The chapter cannot be read" );
        await contents.GoAsync( contents.Targets[ 4 ] );
        Assert.Equal( [ "The chapter cannot be read" ], view.Refused );
        Assert.Equal( 2, contents.Current );

        // A chosen chapter gives way to its sections when the reader goes on to them.
        view.Arrival = _ => Task.FromResult( true );
        await contents.GoAsync( contents.Targets[ 0 ] );
        CheckFollows( view, contents, "a.xhtml", "Start of", 0 );
        CheckFollows( view, contents, "a.xhtml", "Second part", 3 );
    }

    // #414 ("previous/next chapter distinct from previous/next heading and screen") and #436 ("distinct chapter/heading/screen movement", "Test duplicate titles").
    [ Fact( DisplayName = "The heading commands go through every heading of the book in both directions and report its ends" ) ]
    public async Task MovesThroughTheHeadings()
    {
        var session = await LeveledSession();
        using BookView view = new( session );
        List<string> reports = [];
        HeadingNavigator headings = new( view, new( view ), reports.Add );
        view.ReadAt( "a.xhtml", "Start of" );
        foreach ( var expected in new[] { "first", "deep", "second", null } )
        {
            await headings.MoveAsync( true );
            Assert.Equal( expected, Reached().ElementId );
        }

        // The document between them has no heading.
        Assert.Equal( "c.xhtml", Reached().Path );
        Assert.Empty( reports );
        await headings.MoveAsync( true );
        Assert.Equal( [ NavigationText.NoNextHeading ], reports );
        foreach ( var expected in new[] { "second", "deep", "first", null } )
        {
            await headings.MoveAsync( false );
            Assert.Equal( ( "a.xhtml", expected ), ( Reached().Path, Reached().ElementId ) );
        }

        await headings.MoveAsync( false );
        Assert.Equal( [ NavigationText.NoNextHeading, NavigationText.NoPreviousHeading ], reports );

        // Between two headings the commands lead to the ones around the place, also when the draft has moved them.
        var buffer = session.Open( Revision, "a.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "Start of", "The very start of", StringComparison.Ordinal ) );
        view.ReadAt( "a.xhtml", "First part" );
        await headings.MoveAsync( false );
        Assert.Equal( "first", Reached().ElementId );
        view.ReadAt( "a.xhtml", "First part" );
        await headings.MoveAsync( true );
        Assert.Equal( "deep", Reached().ElementId );
        Assert.Equal( buffer.Revision, Assert.IsType<ExplorerHeading>( view.Opened[ ^ 1 ].Target ).Revision );
        return;

        DocumentLocation Reached() => ( ( ExplorerHeading ) view.Opened[ ^ 1 ].Target ).Location;
    }

    /// <summary>The reader goes on to a text by scrolling, and the contents mark the entry that it stands under.</summary>
    private static void CheckFollows( BookView view, ReadingContents contents, string path, string text, int entry )
    {
        view.ReadAt( path, text );
        contents.Follow();
        Assert.Equal( entry, contents.Current );
    }

    /// <summary>A book with three levels, equal titles and a document that the contents do not name.</summary>
    private static async Task<EditingSession> LeveledSession( string last = "<li><a href='c.xhtml'>Two</a></li>" )
    {
        var book = await SpineBook( "levels.epub",
            [ ( "a.xhtml", Document( Levels ) ), ( Continuation, Document( "<p>The first chapter goes on</p>" ) ), ( "c.xhtml", Document( "<h1>Two</h1><p>The end</p>" ) ) ],
            ( "nav.xhtml", Document( "<nav epub:type='toc'><ol><li><a href='a.xhtml'>One</a><ol><li><a href='a.xhtml#first'>Same</a><ol><li><a href='a.xhtml#deep'>Deep</a></li></ol></li>"
                + "<li><a href='a.xhtml#second'>Same</a></li></ol></li>" + last + "</ol></nav>" ), "nav" ) );
        return new( new ReviewProject
        {
            After = book
        } )
        {
            Workspace =
            {
                ActiveSide = Revision,
                ActivePath = "a.xhtml"
            }
        };

        static string Document( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>T</title></head><body>" + body + "</body></html>";
    }

    /// <summary>The paragraph with a text, as a scroll finds it: Design knows the block at the top of the view and the identifier that it has, but no place in the source.</summary>
    private static DocumentLocation Paragraph( EditingSession session, string path, string text )
    {
        var source = session.Open( Revision, path ).Draft;
        using DesignDocument model = new( source );
        return model.LocationAtSource( Revision, path, OffsetOf( source, text ) ) with
        {
            SourceOffset = null,
            TextOffset = 0
        };
    }

    /// <summary>A reader without a window (#414). It keeps where a jump or a scroll led, and a test decides whether and when a jump arrives.</summary>
    private sealed class BookView( EditingSession session ) : IBookNavigationHost, IDisposable
    {
        private readonly Dictionary<( string Path, int Revision ), DesignDocument> _models = [];
        private bool _scrolled;

        public List<( object Target, bool Goes )> Opened { get; } = [];

        public List<string> Refused { get; } = [];

        public Func<object, Task<bool>> Arrival { get; set; } = _ => Task.FromResult( true );

        public EditingSession Session => session;

        public EventWork Events => field ??= new( failure => Report( failure, "" ) );

        public bool Closed => false;

        public bool Rendering => false;

        public T Named<T>( string name, T control ) where T : Control => control;

        public async Task<bool> OpenAsync( object target, Func<bool>? mayRestore = null, bool goes = false )
        {
            Opened.Add( ( target, goes ) );
            if ( !await Arrival( target ) )
                return false;
            if ( target is ReadingPosition viewport )
            {
                Scroll( viewport );
                return true;
            }

            var place = target is ExplorerHeading heading ? heading.Location : ( DocumentLocation ) target;
            session.Workspace.ActivePath = place.Path;
            session.Workspace.ViewFor( place.Side, place.Path ).Position = place;
            _scrolled = false;
            return true;
        }

        public void Scroll( ReadingPosition viewport )
        {
            var ( side, path ) = ( viewport.Location.Side, viewport.Location.Path );
            session.Workspace.ReadingResources[ side ] = path;
            session.Workspace.ViewFor( side, path ).Reading = viewport;
            _scrolled = true;
        }

        /// <summary>The reader scrolls to the paragraph with a text.</summary>
        public void ReadAt( string path, string text ) => Scroll( new( Paragraph( session, path, text ) ) );

        public bool IsReading( BookSide side ) => _scrolled;

        public ReadingPosition? Viewport( BookSide side ) => session.Workspace.ViewFor( side, session.Workspace.ReadingResources[ side ] ).Reading;

        public DesignDocument Model( SourceBuffer buffer )
        {
            if ( !_models.TryGetValue( ( buffer.Path, buffer.Revision ), out var model ) )
            {
                _models[ ( buffer.Path, buffer.Revision ) ] = model = new( buffer.Draft );
            }

            return model;
        }

        public void Report( Exception failure, string title ) => Refused.Add( failure.Message );

        public void HistoryChanged()
        {
        }

        public void Dispose()
        {
            foreach ( var model in _models.Values )
            {
                model.Dispose();
            }
        }
    }
}
