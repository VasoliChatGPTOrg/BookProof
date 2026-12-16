using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite : BookFixtureSuite
{
    private const string Chapter = "book.xhtml";
    private const BookSide Revision = BookSide.Revision;

    private static Task<Book> Load( string name ) => Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ) );

    private static SearchRequest Query( string value ) => new( Revision, null, false, FindScope.LoadedBooks, true, new(), value );

    private static string Caption( string key, params object?[] values ) => key + " " + string.Join( " ", values );

    internal async Task<int> RunAsync()
    {
        // #381, #648 and #684. A note in the next chapter must not update the status of a replacement book.
        await Test( "Navigating to another chapter abandons the note status if the book changes",
            async () =>
        {
            EditingSession reading = new();
            reading.SetBook( Revision, await ChapterBook( ( Chapter, "<p>Start</p>" ),
                ( "second.xhtml", "<p>Word<a id='r' role='doc-noteref' href='#note'>1</a></p><p id='note'>Text</p>" ) ) );
            var replacement = await Load( "revision.epub" );
            using DesignDocument model = new( reading.Open( Revision, Chapter ).Draft );
            List<DocumentLocation> opened = [];
            List<string> status = [];
            NoteNavigator notes = new( () => reading,
                _ => model,
                ( location, current ) =>
            {
                Check( current() );
                opened.Add( location );
                reading.SetBook( Revision, replacement );
                Check( !current() );
                return Task.CompletedTask;
            },
                status.Add );
            await notes.MoveAsync( true );
            Check( opened is [ { Path: "second.xhtml", ElementId: "r" } ] && status.Count == 0 );
        } );

        // #684. Find writes the Changes filter before rebuilding its rows. Ignore both an immediate
        // notification and a delayed echo, but the next session may start with that same filter.
        await Test( "Find and Changes exchange a query only once and only in the Changes scope",
            () =>
        {
            ChangeQueryLink link = new();
            var applied = false;
            link.Apply( "draft", query =>
            {
                applied = query == "draft";
                Check( !link.Accept( FindScope.Changes, "intermediate" ) );
            } );
            Check( applied && !link.Accept( FindScope.Changes, "draft" ) );
            Check( !link.Accept( FindScope.CurrentDocument, "revision" ) );
            Check( link.Accept( FindScope.Changes, "revision" ) );
            Check( !link.Accept( FindScope.Changes, "revision" ) );
            link.Reset();
            Check( link.Accept( FindScope.Changes, "revision" ) );
            return Task.CompletedTask;
        } );

        // #684: the palette shortcut requires two isolated taps inside one interval and consumes both.
        await Test( "Double Shift ignores interrupted or expired taps and does not count either tap twice",
            () =>
        {
            var gesture = new DoubleShiftGesture( TimeSpan.FromMilliseconds( 300 ) );
            Check( !Tap( 0 ) && !Tap( 301 ) && Tap( 601 ) );
            Check( !Tap( 602 ) );
            gesture.KeyDown( Key.LeftShift );
            gesture.KeyDown( Key.A );
            Check( !gesture.KeyUp( Key.LeftShift, TimeSpan.FromMilliseconds( 603 ) ) );
            Check( !Tap( 604 ) && Tap( 605 ) );
            return Task.CompletedTask;

            bool Tap( int milliseconds )
            {
                gesture.KeyDown( Key.RightShift );
                return gesture.KeyUp( Key.RightShift, TimeSpan.FromMilliseconds( milliseconds ) );
            }
        } );

        await ReadingContents();

        var services = new ServiceCollection();
        services.AddSingleton<SearchText>( Caption );
        await using var available = ModuleComposition.Build( services, [ new NavigationModule() ] );
        var providers = available.GetServices<PlaceSearchProvider>().ToDictionary( provider => provider.Category );

        // #647 (0a615f82). The host can omit the two book providers without losing other categories.
        await Test( "Only the installed book module contributes structure and file search",
            async () =>
        {
            await using var empty = ModuleComposition.Build( new ServiceCollection(), [] );
            Check( !empty.GetServices<PlaceSearchProvider>().Any() );
            Check( providers.Keys.Order().SequenceEqual( [ SearchCategory.Structure, SearchCategory.Files ] ) );
            Check( typeof( PlaceSearchProvider ).Assembly.GetName().Name == "BookProof.Ribbon.Contracts" );
        } );

        var outlines = providers[ SearchCategory.Structure ].FindAsync;
        var files = providers[ SearchCategory.Files ].FindAsync;
        var session = new EditingSession();
        var book = await Load( "revision.epub" );
        session.SetBook( Revision, book );
        session.SetBook( BookSide.Original, await Load( "original.html" ) );

        // #223 (84bf36b9). Both books contribute, with the revision first and a per-category preview limit.
        await Test( "Outline matches retain order, source locations and captions without opening drafts",
            async () =>
        {
            var query = Query( "EDITORIAL" );
            var matches = await outlines( session, query, 100, CancellationToken.None );
            var targets = matches.Select( match => ( DocumentLocation ) match.Target ).ToArray();
            Check( targets.Select( location => location.Side ).Distinct().SequenceEqual( [ Revision, BookSide.Original ] ) );
            Check( targets.All( location => location.SourceOffset >= 0 ) );
            Check( matches.All( match => match.CanOpen?.Invoke( session ) == true && match.Detail.StartsWith( "SearchStructureDetail ", StringComparison.Ordinal ) ) );
            var preview = await outlines( session, query, 1, CancellationToken.None );
            Check( preview.Single().Target.Equals( targets[ 0 ] ) );
            Check( !session.Buffers.Any() && !session.CanUndo );
        } );

        // #647 and #223 (0a615f82). A changed source invalidates its offsets but leaves its file and the other book usable.
        await Test( "A heading follows its exact draft while file results survive edits to the same resource",
            async () =>
        {
            var matches = await outlines( session, Query( "editorial" ), 20, CancellationToken.None );
            var heading = matches.First( match => match.Target is DocumentLocation { Side: Revision, Path: Chapter } );
            var original = matches.First( match => match.Target is DocumentLocation { Side: BookSide.Original } );
            var file = ( await files( session, Query( Chapter ), 1, CancellationToken.None ) ).Single();
            Check( file is { Target: DocumentLocation { Side: Revision, Path: Chapter }, Detail: "TwoPartDetail Revision book.xhtml" } );
            var buffer = session.Open( Revision, Chapter );
            var source = buffer.Draft;
            session.UpdateDraft( buffer, "<html" );
            Check( heading.CanOpen?.Invoke( session ) == false && original.CanOpen?.Invoke( session ) == true );
            Check( file.CanOpen?.Invoke( session ) == true );
            var skipped = CapturedSearch.Capture( session, Query( "editorial" ), Caption, CancellationToken.None );
            Check( skipped.Skipped.Any( reason => reason.Contains( "RenderedSearchInvalidDraft", StringComparison.Ordinal ) ) );
            Check( skipped.Inputs.All( item => item.Side != Revision || item.Path != Chapter ) );
            var raw = CapturedSearch.Capture( session, Query( "html" ) with
            {
                Rendered = false
            }, Caption, CancellationToken.None );
            Check( raw.Inputs.Any( item => item is { Path: Chapter, Side: Revision, Source: "<html" } ) );
            Check( buffer.Draft == "<html" && book.GetDocumentSource( Chapter ) == source );
            session.UpdateDraft( buffer, source );
            Check( heading.CanOpen?.Invoke( session ) == true );
        } );

        // #647. Two copies can share every path and byte. A location in one must never open in its replacement.
        await Test( "Replacing a book invalidates its heading and file even when all content matches",
            async () =>
        {
            var file = ( await files( session, Query( Chapter ), 1, CancellationToken.None ) ).Single();
            var heading = ( await outlines( session, Query( "editorial" ), 1, CancellationToken.None ) ).Single();
            session.SetBook( Revision, await Load( "revision.epub" ) );
            Check( file.CanOpen?.Invoke( session ) == false && heading.CanOpen?.Invoke( session ) == false );
            Check( session is { HasDrafts: false, CanUndo: false } );
        } );

        // #647 (1d6ced3b). A cancelled query cannot start another scan or return the preceding query's results.
        await Test( "All four place providers respect zero limits and cancellation before opening documents",
            async () =>
        {
            using CancellationTokenSource cancelled = new();
            await cancelled.CancelAsync();
            using ReviewAnalysis review = new();
            var text = DocumentPlaceProviders.Text( ( _, _, _ ) => throw new InvalidOperationException( "Unexpected scan" ), _ => Chapter );
            foreach ( var find in providers.Values.Append( text ).Append( Comparisons( review ) ).Select( provider => provider.FindAsync ) )
            {
                Check( ( await find( session, Query( "book" ), 0, CancellationToken.None ) ).Count == 0 );
                try
                {
                    await find( session, Query( "book" ), 10, cancelled.Token );
                    Check( false, "The provider ignored cancellation" );
                }
                catch ( OperationCanceledException error )
                {
                    Check( error.CancellationToken == cancelled.Token );
                }
            }
        } );
        await FindSessions( available.GetRequiredService<IServiceScopeFactory>() );
        await CommandBindings( available.GetRequiredService<IServiceScopeFactory>() );
        await ProviderChecks();
        await SummaryChecks();
        await ViewChecks();
        return Complete();
    }
}
