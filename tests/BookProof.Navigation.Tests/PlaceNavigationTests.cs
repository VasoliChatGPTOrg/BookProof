using System.Runtime.CompilerServices;
using Vipl.BookProof.Core;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Ribbon;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class PlaceNavigationTests
{
    // #647, #684. Focusing Changes can rebuild rows or retire the comparison that authorized the result.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task ResolvesVisibleRowAfterFocus( bool replaceSession )
    {
        var host = new Host();
        var updated = host.Row with
        {
            Number = 2
        };
        host.OnFocus = () =>
        {
            host.Row = updated;
            if ( replaceSession )
            {
                host.AvailableSession = new();
            }
        };
        PlaceNavigation navigation = new( host, host.SearchAsync );
        await navigation.OpenAsync( new( SearchCategory.Changes, "match", "", host.Row ) );
        Assert.Same( replaceSession ? null : updated, host.Selected );
    }

    // #647. A completed category remains usable after another provider fails, but never in a new session.
    [ Theory ]
    [ InlineData( SearchCategory.All, SearchEverywhere.GroupPreviewLimit ) ]
    [ InlineData( SearchCategory.Changes, SearchEverywhere.GroupLimit ) ]
    public async Task PreservesOnlyCurrentGroups( SearchCategory category, int expectedLimit )
    {
        var host = new Host();
        PlaceNavigation navigation = new( host, host.SearchAsync );
        var results = await navigation.SearchAsync( "match", category, TestContext.Current.CancellationToken );
        Assert.Same( host.Row, Assert.Single( results ).Target );
        Assert.Equal( expectedLimit, host.Limit );
        Assert.Equal( 1, host.Failures );
        host.ReplaceDuringSearch = true;
        Assert.Empty( await navigation.SearchAsync( "match", category, TestContext.Current.CancellationToken ) );
        Assert.Equal( 1, host.Failures );
    }

    private sealed partial class Host : ISearchEverywhereHost
    {
        public EditingSession? AvailableSession { get; set; } = new();

        public int DelayMilliseconds => 0;

        internal TextChange Row { get; set; } = new( 1, 0, 1, 0, 1, "a", "b", "same" );

        public IEnumerable<TextChange> Changes => [ Row ];

        internal Action? OnFocus { get; set; }

        internal TextChange? Selected { get; private set; }

        internal bool ReplaceDuringSearch { get; set; }

        internal int Limit { get; private set; }

        internal int Failures { get; private set; }

        internal async IAsyncEnumerable<PlaceMatch> SearchAsync( EditingSession session, SearchRequest request, SearchCategory category, int limit,
            [ EnumeratorCancellation ] CancellationToken ct )
        {
            Assert.Same( AvailableSession, session );
            Assert.Equal( FindScope.LoadedBooks, request.Scope );
            Assert.True( category is SearchCategory.All or SearchCategory.Changes );
            Limit = limit;
            yield return new( SearchCategory.Changes, request.Query, "", Row );
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            if ( ReplaceDuringSearch )
            {
                AvailableSession = new();
            }
            throw new IOException();
        }

        public Task FocusChangesAsync()
        {
            OnFocus?.Invoke();
            return Task.CompletedTask;
        }

        public void SelectChange( TextChange change ) => Selected = change;

        public string Failure( Exception exception, string operation, string? context = null )
        {
            Assert.IsType<IOException>( exception );
            Assert.Equal( ( NavigationText.SearchEverywhere, NavigationText.SearchFailed ), ( operation, context ) );
            Failures ++;
            return nameof( Failure );
        }

        public void Report( string message ) => Assert.Equal( nameof( Failure ), message );

        public void ClearChangeQuery() => throw new InvalidOperationException();

        public Task OpenMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? books ) => throw new InvalidOperationException();

        public Task OpenLocationAsync( DocumentLocation location, Func<bool> current ) => throw new InvalidOperationException();
    }
}
