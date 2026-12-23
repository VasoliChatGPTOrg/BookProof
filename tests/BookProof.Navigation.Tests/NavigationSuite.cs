using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite : BookFixtureSuite
{
    // #654. Resolve both navigation providers from the same host as the active search.
    private static ( FindPlaces Outlines, FindPlaces Files ) DocumentProviders( IServiceProvider available )
    {
        var providers = available.GetServices<PlaceSearchProvider>().ToDictionary( provider => provider.Category );
        return ( providers[ SearchCategory.Structure ].FindAsync, providers[ SearchCategory.Files ].FindAsync );
    }

    private const string Chapter = "book.xhtml";
    private const BookSide Revision = BookSide.Revision;

    private static Task<Book> Load( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ), ct: TestContext.Current.CancellationToken );

    private static SearchRequest Query( string value ) => new( Revision, null, false, FindScope.LoadedBooks, true, new(), value );

    private static string Caption( string key, params object?[] values ) => key + " " + string.Join( " ", values );

    private static ServiceProvider NavigationHost()
    {
        var services = new ServiceCollection();
        services.AddSingleton<SearchText>( Caption );
        return ModuleComposition.Build( services, [ new NavigationModule() ] );
    }

    private static async Task<EditingSession> SearchBooksAsync()
    {
        var session = new EditingSession();
        session.SetBook( Revision, await Load( "revision.epub" ) );
        session.SetBook( BookSide.Original, await Load( "original.html" ) );
        return session;
    }

    // #643 and #684. A note can contain ordinary links before its return link and nested text inside both.
    [ Fact ]
    public async Task FollowsSelectedAnchorOrSemanticBacklink()
    {
        EditingSession session = new();
        var book = await ChapterBook( ( Chapter, "<aside role='doc-footnote'><span id='body'>Note</span><a href='#body'><b id='inner'>Link</b></a><a role='doc-backlink' href='second.xhtml#ref'>Back</a></aside>" ),
            ( "second.xhtml", "<p id='ref'>Source</p>" ) );
        session.SetBook( Revision, book );
        session.Open( Revision, Chapter );
        var document = book.FindDocument( Chapter )!.Dom;
        List<DocumentLocation> opened = [];
        List<string> status = [];
        NoteNavigator notes = new( () => session,
            () => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(),
            ( location, current, goes ) =>
        {
            // #414 ("Exact fragment navigation"): the target of a link is a place to go on reading from.
            Assert.True( current() && goes );
            opened.Add( location );
            return Task.CompletedTask;
        },
            status.Add );
        var body = document.GetElementById( "body" );
        await notes.FollowAsync( body, false, () => "missing" );
        await notes.FollowAsync( body, true, () => "missing" );
        await notes.FollowAsync( document.GetElementById( "inner" ), false, () => "missing" );
        Assert.Equal( [ "missing" ], status );
        Assert.Equal( [ "second.xhtml", Chapter ], opened.Select( target => target.Path ) );
        Assert.Equal( [ "ref", "body" ], opened.Select( target => target.ElementId ) );
        Assert.All( opened, target => Assert.Equal( Revision, target.Side ) );
    }

    // #381, #648 and #684. A note in the next chapter must not update the status of a replacement book.
    [ Fact( DisplayName = "Navigating to another chapter abandons the note status if the book changes" ) ]
    public async Task RetiresNoteStatus()
    {
        EditingSession reading = new();
        reading.SetBook( Revision, await ChapterBook( ( Chapter, "<p>Start</p>" ), ( "second.xhtml", "<p>Word<a id='r' role='doc-noteref' href='#note'>1</a></p><p id='note'>Text</p>" ) ) );
        var replacement = await Load( "revision.epub" );
        using DesignDocument model = new( reading.Open( Revision, Chapter ).Draft );
        List<DocumentLocation> opened = [];
        List<string> status = [];
        NoteNavigator notes = new( () => reading,
            () => null,
            _ => model,
            ( location, current, goes ) =>
        {
            // #414: moving between the note references only shows the next one, so the text around it stays where it can.
            Assert.True( current() && !goes );
            opened.Add( location );
            reading.SetBook( Revision, replacement );
            Assert.False( current() );
            return Task.CompletedTask;
        },
            status.Add );
        await notes.MoveAsync( true );
        Assert.True( opened is [ { Path: "second.xhtml", ElementId: "r" } ] && status.Count == 0 );
    }

    // #381 (d8117d0c) and #414. A reader who turns pages reads a document that need not be the active one. After a move the place lies inside the reference that was reached.
    [ Fact( DisplayName = "The next and the previous note are those after and before the place that is being read" ) ]
    public async Task NotesFromThePlace()
    {
        const string second = "second.xhtml";
        EditingSession session = new();
        session.SetBook( Revision,
            await ChapterBook( ( Chapter, "<p>One" + Reference( "a" ) + " two" + Reference( "b" ) + "</p>" ), ( second, "<p>Three" + Reference( "c" ) + " four" + Reference( "d" ) + " end</p>" ) ) );
        session.Open( Revision, Chapter );
        var read = session.Open( Revision, second );
        using DesignDocument model = new( read.Draft );
        var place = 0;
        List<string?> opened = [];
        NoteNavigator notes = new( () => session,
            () => ( read, place ),
            buffer => buffer == read ? model : throw new InvalidOperationException(),
            Open,
            message => Assert.False( string.IsNullOrEmpty( message ) ) );
        await MoveFromAsync( "Three", "b", "c" );
        await MoveFromAsync( "c</a>", "b", "d" );
        await MoveFromAsync( " four", "c", "d" );
        await MoveFromAsync( " end", "d", null );
        return;

        static string Reference( string id ) => $"<a id='{id}' role='doc-noteref' href='#note'>{id}</a>";

        Task Open( DocumentLocation location, Func<bool> current, bool focus )
        {
            opened.Add( location.ElementId );
            return Task.CompletedTask;
        }

        async Task MoveFromAsync( string text, string? before, string? after )
        {
            place = OffsetOf( read.Draft, text );
            opened.Clear();
            await notes.MoveAsync( false );
            await notes.MoveAsync( true );
            Assert.Equal( [ .. new[] { before, after }.OfType<string>() ], opened );
        }
    }

    // #684. Find writes the Changes filter before rebuilding its rows. Ignore both an immediate
    // notification and a delayed echo, but the next session may start with that same filter.
    [ Fact( DisplayName = "Find and Changes exchange a query only once and only in the Changes scope" ) ]
    public void TransfersQueryOnce()
    {
        ChangeQueryLink link = new();
        var applied = false;
        link.Apply( "draft", query =>
        {
            applied = query == "draft";
            Assert.False( link.Accept( FindScope.Changes, "intermediate" ) );
        } );
        Assert.True( applied && !link.Accept( FindScope.Changes, "draft" ) );
        Assert.False( link.Accept( FindScope.CurrentDocument, "revision" ) );
        Assert.True( link.Accept( FindScope.Changes, "revision" ) );
        Assert.False( link.Accept( FindScope.Changes, "revision" ) );
        link.Reset();
        Assert.True( link.Accept( FindScope.Changes, "revision" ) );
    }

    // #684: the palette shortcut requires two isolated taps inside one interval and consumes both.
    [ Fact( DisplayName = "Double Shift ignores interrupted or expired taps and does not count either tap twice" ) ]
    public void IgnoresInterruptedTaps()
    {
        var gesture = new DoubleShiftGesture( TimeSpan.FromMilliseconds( 300 ) );
        Assert.True( !Tap( 0 ) && !Tap( 301 ) && Tap( 601 ) );
        Assert.False( Tap( 602 ) );
        gesture.KeyDown( Key.LeftShift );
        gesture.KeyDown( Key.A );
        Assert.False( gesture.KeyUp( Key.LeftShift, TimeSpan.FromMilliseconds( 603 ) ) );
        Assert.True( !Tap( 604 ) && Tap( 605 ) );
        return;
        bool Tap( int milliseconds )
        {
            gesture.KeyDown( Key.RightShift );
            return gesture.KeyUp( Key.RightShift, TimeSpan.FromMilliseconds( milliseconds ) );
        }
    }

    // #647 (0a615f82). The host can omit the two book providers without losing other categories.
    [ Fact( DisplayName = "Only the installed book module contributes structure and file search" ) ]
    public async Task RegistersBookProviders()
    {
        await using var available = NavigationHost();
        var providers = available.GetServices<PlaceSearchProvider>().ToDictionary( provider => provider.Category );
        await using var empty = ModuleComposition.Build( new ServiceCollection(), [] );
        Assert.False( empty.GetServices<PlaceSearchProvider>().Any() );
        Assert.True( providers.Keys.Order().SequenceEqual( [ SearchCategory.Structure, SearchCategory.Files ] ) );
        Assert.Equal( "BookProof.Ribbon.Session", typeof( PlaceSearchProvider ).Assembly.GetName().Name );
    }

    // #223 (84bf36b9). Both books contribute, with the revision first and a per-category preview limit.
    [ Fact( DisplayName = "Outline matches retain order, source locations and captions without opening drafts" ) ]
    public async Task PreservesOutlineOrder()
    {
        await using var available = NavigationHost();
        var ( outlines, _ ) = DocumentProviders( available );
        var session = await SearchBooksAsync();
        var query = Query( "EDITORIAL" );
        var matches = await outlines( session, query, 100, CancellationToken.None );
        var targets = matches.Select( match => ( DocumentLocation ) match.Target ).ToArray();
        Assert.True( targets.Select( location => location.Side ).Distinct().SequenceEqual( [ Revision, BookSide.Original ] ) );
        Assert.True( targets.All( location => location.SourceOffset >= 0 ) );
        Assert.True( matches.All( match => match.CanOpen?.Invoke( session ) == true && match.Detail.StartsWith( "SearchStructureDetail ", StringComparison.Ordinal ) ) );
        var preview = await outlines( session, query, 1, CancellationToken.None );
        Assert.True( preview.Single().Target.Equals( targets[ 0 ] ) );
        Assert.True( !session.Buffers.Any() && !session.CanUndo );
    }

    // #647 and #223 (0a615f82). A changed source invalidates its offsets but leaves its file and the other book usable.
    [ Fact( DisplayName = "A heading follows its exact draft while file results survive edits to the same resource" ) ]
    public async Task ValidatesHeadingDraft()
    {
        await using var available = NavigationHost();
        var ( outlines, files ) = DocumentProviders( available );
        var session = await SearchBooksAsync();
        var book = session.Project.After!;
        var matches = await outlines( session, Query( "editorial" ), 20, CancellationToken.None );
        var heading = matches.First( match => match.Target is DocumentLocation { Side: Revision, Path: Chapter } );
        var original = matches.First( match => match.Target is DocumentLocation { Side: BookSide.Original } );
        var file = ( await files( session, Query( Chapter ), 1, CancellationToken.None ) ).Single();
        Assert.True( file is { Target: DocumentLocation { Side: Revision, Path: Chapter }, Detail: "TwoPartDetail Revision book.xhtml" } );
        var buffer = session.Open( Revision, Chapter );
        var source = buffer.Draft;
        session.UpdateDraft( buffer, "<html" );
        Assert.True( heading.CanOpen?.Invoke( session ) == false && original.CanOpen?.Invoke( session ) == true );
        Assert.True( file.CanOpen?.Invoke( session ) );
        var skipped = CapturedSearch.Capture( session, Query( "editorial" ), Caption, CancellationToken.None );
        Assert.True( skipped.Skipped.Any( reason => reason.Contains( "RenderedSearchInvalidDraft", StringComparison.Ordinal ) ) );
        Assert.True( skipped.Inputs.All( item => item.Side != Revision || item.Path != Chapter ) );
        var raw = CapturedSearch.Capture( session, Query( "html" ) with
        {
            Rendered = false
        }, Caption, CancellationToken.None );
        Assert.True( raw.Inputs.Any( item => item is { Path: Chapter, Side: Revision, Source: "<html" } ) );
        Assert.True( buffer.Draft == "<html" && book.GetDocumentSource( Chapter ) == source );
        session.UpdateDraft( buffer, source );
        Assert.True( heading.CanOpen?.Invoke( session ) );
    }

    // #647. Two copies can share every path and byte. A location in one must never open in its replacement.
    [ Fact( DisplayName = "Replacing a book invalidates its heading and file even when all content matches" ) ]
    public async Task RetiresReplacedBook()
    {
        await using var available = NavigationHost();
        var ( outlines, files ) = DocumentProviders( available );
        var session = await SearchBooksAsync();
        var file = ( await files( session, Query( Chapter ), 1, CancellationToken.None ) ).Single();
        var heading = ( await outlines( session, Query( "editorial" ), 1, CancellationToken.None ) ).Single();
        session.SetBook( Revision, await Load( "revision.epub" ) );
        Assert.True( file.CanOpen?.Invoke( session ) == false && heading.CanOpen?.Invoke( session ) == false );
        Assert.True( session is { HasDrafts: false, CanUndo: false } );
    }

    // #647 (1d6ced3b). A cancelled query cannot start another scan or return the preceding query's results.
    [ Fact( DisplayName = "All four place providers respect zero limits and cancellation before opening documents" ) ]
    public async Task HonorsCancellation()
    {
        await using var available = NavigationHost();
        var providers = available.GetServices<PlaceSearchProvider>().ToDictionary( provider => provider.Category );
        var session = await SearchBooksAsync();
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        // #704. Navigation by itself contributes no comparison provider.
        Assert.DoesNotContain( SearchCategory.Changes, providers.Keys );
        var text = DocumentPlaceProviders.Text( ( _, _, _ ) => throw new InvalidOperationException( "Unexpected scan" ), _ => Chapter );
        var changes = DocumentPlaceProviders.Changes( _ => throw new InvalidOperationException( "Unexpected comparison" ),
            ( _, _ ) => throw new InvalidOperationException( "Unexpected change" ) );
        foreach ( var find in providers.Values.Append( text ).Append( changes ).Select( provider => provider.FindAsync ) )
        {
            Assert.Empty( await find( session, Query( "book" ), 0, CancellationToken.None ) );
            try
            {
                await find( session, Query( "book" ), 10, cancelled.Token );
                Assert.Fail( "The provider ignored cancellation" );
            }
            catch ( OperationCanceledException error )
            {
                Assert.True( error.CancellationToken == cancelled.Token );
            }
        }
    }
}
