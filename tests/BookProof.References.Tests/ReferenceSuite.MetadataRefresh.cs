using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    /// <summary>A provider with fixed pages per library; a library listed in <paramref name="failAfter"/> fails once that many pages were read.</summary>
    private sealed class PagedLibrary( Dictionary<string, BibliographicItem[]> libraries, Dictionary<string, int> failAfter, int pageSize ) : ItemsOnlyLibrary
    {
        public List<ReferenceQuery> Queries { get; } = [];

        public override Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default )
        {
            Queries.Add( query );
            if ( failAfter.TryGetValue( query.Library, out var pages ) && query.Start >= pages * pageSize )
            {
                throw new ReferenceProviderException( ReferenceProviderStatus.NotRunning, "offline" );
            }
            var items = libraries[ query.Library ];
            return Task.FromResult( new ReferencePage( [ .. items.Skip( query.Start ).Take( pageSize ) ], items.Length, query.Start, 0 ) );
        }
    }

    private static BibliographicItem ProviderItem( string library, string key, string title, string? version = "1" ) =>
        new( new( "zotero", library, key ), new()
        {
            Type = "book",
            Title = title,
            Creators = [ new( "author", "Kant", "Immanuel" ) ]
        }, version );

    // Issue #687, transferred from #394: "Re-read selected provider metadata only when explicitly requested, compare snapshots and show
    // missing/deleted/changed entries", "handle partial provider failures without stale destructive writes", "support missing metadata
    // without invented output". Protects that only selected records are compared, that a changed record names its differing fields, that a
    // record is missing only when its library was read to the end, that a library failing part of the way leaves only its unread records
    // unavailable, that applying replaces only changed snapshots as one Undo step and keeps missing and unavailable ones, that a stale
    // library is refused and that cancellation reads nothing further.
    [ Fact( DisplayName = "An explicit provider re-read reports changed, unchanged, missing and unavailable records and applies only changes in one Undo step" ) ]
    public async Task ProviderMetadataRefresh()
    {
        var changed = ProviderItem( "user:1", "A", "Kritik der reinen Vernunft" );
        var unchanged = ProviderItem( "user:1", "B", "Prolegomena" );
        var deleted = ProviderItem( "user:1", "E", "Gelöscht" );
        var readBeforeFailure = ProviderItem( "group:2", "C", "Metaphysik der Sitten" );
        var unread = ProviderItem( "group:2", "D", "Anthropologie" );
        var notSelected = ProviderItem( "user:1", "F", "Logik" );
        CitationLibrary saved = new()
        {
            Items = [ changed, unchanged, deleted, readBeforeFailure, unread, notSelected ]
        };
        var currentA = changed with
        {
            Metadata = changed.Metadata with
            {
                Title = "Critik der reinen Vernunft",
                Date = "1787",
                Creators = []
            },
            Version = "2"
        };
        PagedLibrary provider = new( new()
        {
            [ "user:1" ] = [ ProviderItem( "user:1", "X", "Andere" ), unchanged, currentA, notSelected with
            {
                Version = "9"
            } ],
            [ "group:2" ] = [ readBeforeFailure, ProviderItem( "group:2", "Y", "Andere" ), unread ]
        },
            new()
            {
                [ "group:2" ] = 1
            },
            2 );

        var refresh = await ReferenceMetadataRefresh.ReadAsync( saved, [ changed.Key, unchanged.Key, deleted.Key, readBeforeFailure.Key, unread.Key ], provider,
            TestContext.Current.CancellationToken );
        Assert.Equal( [ ReferenceMetadataStatus.Changed, ReferenceMetadataStatus.Unchanged, ReferenceMetadataStatus.Missing, ReferenceMetadataStatus.Unchanged,
            ReferenceMetadataStatus.Unavailable ], refresh.Changes.Select( change => change.Status ) );
        Assert.Equal( [ "Title", "Date", "Creators", "Version" ], refresh.Changes[ 0 ].Fields );
        Assert.Equal( ReferenceProviderStatus.NotRunning, refresh.Changes[ 4 ].Failure );

        var applied = refresh.Apply();
        Assert.Equal( [ currentA, unchanged, deleted, readBeforeFailure, unread, notSelected ], applied.Items );
        // A provider record without creators is kept as it reads; nothing is filled in from the old snapshot.
        Assert.Empty( applied.Items[ 0 ].Metadata.Creators );

        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        session.ChangeCitations( session.Project.Citations, saved );
        var stale = await ReferenceMetadataRefresh.ReadAsync( session.Project.Citations, [ changed.Key ], provider, TestContext.Current.CancellationToken );
        var fresh = await ReferenceMetadataRefresh.ReadAsync( session.Project.Citations, [ changed.Key ], provider, TestContext.Current.CancellationToken );
        fresh.Commit( session );
        Assert.Equal( currentA, session.Project.Citations.Items[ 0 ] );
        Assert.Equal( 2, session.HistoryCount );
        Assert.Throws<BookOperationRefusedException>( () => stale.Commit( session ) );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( changed, session.Project.Citations.Items[ 0 ] );

        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        var queries = provider.Queries.Count;
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => ReferenceMetadataRefresh.ReadAsync( saved, [ changed.Key ], provider, cancelled.Token ) );
        Assert.Equal( queries, provider.Queries.Count );
    }
}
