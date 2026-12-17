using System.Text.Json.Serialization;
using Xunit;

namespace Vipl.BookProof.Preferences.Tests;

[ JsonSerializable( typeof( string[] ) ) ]
internal sealed partial class TestPreferences : JsonSerializerContext;

public sealed class PreferenceSuite : IDisposable
{
    /// <summary>How long a store operation may take before the test treats it as blocked by another store.</summary>
    private static readonly TimeSpan PreferenceStoreBlockedTimeout = TimeSpan.FromSeconds( 10 );
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory( "bookproof-preferences" );

    public void Dispose() => _directory.Delete( true );

    private PreferenceStore<string[]> Store( string file ) =>
        new( Path.Combine( _directory.FullName, file ), [], TestPreferences.Default.StringArray );

    // #651 and #653: merge another window's update even after a cached read.
    [ Fact( DisplayName = "Preference updates preserve changes from another window" ) ]
    public void MergesConcurrentChanges()
    {
        var first = Store( "sources.json" );
        var second = Store( "sources.json" );
        Assert.Empty( first.Current );
        second.Write( [ "Serbian" ] );
        Assert.True( first.TryUpdate( sources => [ .. sources, "English" ] ) );
        Assert.Equal( new[] { "Serbian", "English" }, second.Read() );
    }

    // #651 and #667. Preserve the lazy load check from GuiSuite.PreferenceStores.
    [ Fact( DisplayName = "Constructing a preference store reads nothing and its first load runs off the calling thread" ) ]
    public async Task LoadsOnDemand()
    {
        // #667. Model a UI caller. A thread pool worker can inline its queued read during a synchronous wait.
        await Task.Factory.StartNew( CheckFirstLoad, TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning, TaskScheduler.Default );
    }

    private void CheckFirstLoad()
    {
        var path = Path.Combine( _directory.FullName, "first-load.json" );
        int? loadingThread = null;
        var store = new PreferenceStore<string[]>( path, [], TestPreferences.Default.StringArray, normalize: value =>
        {
            loadingThread = Environment.CurrentManagedThreadId;
            return value;
        } );
        PreferenceFile.WriteJson( path, [ "written after construction" ], TestPreferences.Default.StringArray );
        Assert.Equal( "written after construction", Assert.Single( store.Current ) );
        Assert.NotNull( loadingThread );
        Assert.NotEqual( Environment.CurrentManagedThreadId, loadingThread.Value );
    }

    // #651 and #667. The other path must finish before the first lock is released.
    [ Fact( DisplayName = "Preference stores at different paths do not wait for each other" ) ]
    public async Task WritesIndependently()
    {
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        using var release = new ManualResetEventSlim();
        var held = Store( "held.json" );
        var other = Store( "other.json" );
        var holding = held.UpdateAsync( value =>
        {
            entered.SetResult();
            Assert.True( release.Wait( PreferenceStoreBlockedTimeout, token ) );
            return [ .. value, "held" ];
        }, token );
        var writing = Task.CompletedTask;
        try
        {
            await entered.Task.WaitAsync( PreferenceStoreBlockedTimeout, token );
            writing = Task.Run( () => other.Write( [ "other" ] ), token );
            await writing.WaitAsync( PreferenceStoreBlockedTimeout, token );
        }
        finally
        {
            release.Set();
            await Task.WhenAll( writing, holding );
        }
        Assert.Equal( "other", Assert.Single( await other.ReadAsync( token ) ) );
        Assert.Equal( "held", Assert.Single( await held.ReadAsync( token ) ) );
    }
}
