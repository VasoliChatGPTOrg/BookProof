using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    /// <summary>A provider whose tests read only library pages; the other members are not part of those scenarios.</summary>
    private abstract class ItemsOnlyLibrary : IReferenceProvider
    {
        public abstract Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default );

        public Task<ReferenceProviderState> CheckAsync( CancellationToken ct = default ) => throw new NotSupportedException();

        public Task<ImmutableArray<ReferenceLibraryInfo>> LibrariesAsync( CancellationToken ct = default ) => throw new NotSupportedException();

        public Task<ImmutableArray<ReferenceCollection>> CollectionsAsync( string library, CancellationToken ct = default ) => throw new NotSupportedException();
    }

    // #659 and #387: a transport may finish after its search was superseded, even when passed a cancellation token.
    private sealed class DelayedLibrary( Func<Task<ReferencePage>> respond ) : ItemsOnlyLibrary
    {
        public override Task<ReferencePage> ItemsAsync( ReferenceQuery query, CancellationToken ct = default ) => respond();
    }

    // #387 requires real cached records and cancellation. Neither a late page nor a late refusal may answer a cancelled search.
    [ Fact( DisplayName = "A cancelled library search cannot replace the latest offline results" ) ]
    public async Task CancelledLibraryRead()
    {
        var item = CitedWorks().Items[ 0 ];
        ReferenceQuery query = new( item.Key.Library );
        ReferencePage current = new( [ item ], 1, 0, 0 );
        foreach ( var refused in new[] { false, true }

        )
        {
            TaskCompletionSource<ReferencePage> delayed = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var response = delayed.Task;
            var reader = new ReferenceLibraryReader( new DelayedLibrary( () => response ) );
            using var cancellation = new CancellationTokenSource();
            var first = reader.ReadAsync( query, cancellation.Token );
            await cancellation.CancelAsync();
            // The replacement search and the later offline lookup have independent lifetimes.
            response = Task.FromResult( current );
            Assert.True( ( await reader.ReadAsync( query, CancellationToken.None ) ).Page == current );
            if ( refused )
            {
                delayed.SetException( Offline() );
            }
            else
            {
                delayed.SetResult( new( [], 0, 0, 0 ) );
            }

            try
            {
                await first;
            }
            catch ( OperationCanceledException error )
            {
                Assert.True( error.CancellationToken == cancellation.Token );
            }

            Assert.True( first.IsCanceled, "A superseded search returned a late result" );
            response = Task.FromException<ReferencePage>( Offline() );
            var offline = await reader.ReadAsync( query, CancellationToken.None );
            Assert.True( offline.Offline && offline.Page == current, "A cancelled search replaced the current cached library page" );
        }

        return;
        static ReferenceProviderException Offline() => new( ReferenceProviderStatus.NotRunning, "Offline" );
    }
}
