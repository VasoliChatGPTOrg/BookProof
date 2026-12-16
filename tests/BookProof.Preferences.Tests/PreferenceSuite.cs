using System.Text.Json.Serialization;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Preferences.Tests;

[ JsonSerializable( typeof( string[] ) ) ]
internal sealed partial class TestPreferences : JsonSerializerContext;

internal sealed class PreferenceSuite : BookFixtureSuite
{
    /// <summary>How long a store operation may take before the test treats it as blocked by another store.</summary>
    private static readonly TimeSpan PreferenceStoreBlockedTimeout = TimeSpan.FromSeconds( 10 );

    internal async Task<int> RunAsync()
    {
        // #651 and #653: a second module instance must merge a preference update with the newest file, even after a cached read.
        await Test( "Preference updates preserve changes from another window",
            () =>
        {
            var folder = Directory.CreateTempSubdirectory( "bookproof-preferences" );
            try
            {
                var path = Path.Combine( folder.FullName, "sources.json" );
                var first = new PreferenceStore<string[]>( path, [], TestPreferences.Default.StringArray );
                var second = new PreferenceStore<string[]>( path, [], TestPreferences.Default.StringArray );
                Check( first.Current.Length == 0 );
                second.Write( [ "Serbian" ] );
                Check( first.TryUpdate( sources => [ .. sources, "English" ] ) );
                Check( second.Read().SequenceEqual( [ "Serbian", "English" ] ) );
            }
            finally
            {
                folder.Delete( true );
            }
            return Task.CompletedTask;
        } );

        var directory = Directory.CreateTempSubdirectory( "bookproof-stores" );
        try
        {
            await IndependentStores( directory );
        }
        finally
        {
            directory.Delete( true );
        }
        return Complete();
    }

    // #651 and #667. Preserve the lazy load and independent update checks from GuiSuite.PreferenceStores.
    private async Task IndependentStores( DirectoryInfo directory )
    {
        await Test( "Constructing a preference store reads nothing and its first load runs off the calling thread",
            () =>
        {
            var path = Path.Combine( directory.FullName, "first-load.json" );
            int? loadingThread = null;
            var store = new PreferenceStore<string[]>( path, [], TestPreferences.Default.StringArray, normalize: value =>
            {
                loadingThread = Environment.CurrentManagedThreadId;
                return value;
            } );
            PreferenceFile.WriteJson( path, new[] { "written after construction" }, TestPreferences.Default.StringArray );
            Check( store.Current.SequenceEqual( [ "written after construction" ] ), "The store read its file while it was constructed." );
            Check( loadingThread is { } thread && thread != Environment.CurrentManagedThreadId, "The first load ran on the thread that asked for the value." );
            return Task.CompletedTask;
        } );

        await Test( "Preference stores at different paths do not wait for each other",
            async () =>
        {
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var held = new PreferenceStore<string[]>( Path.Combine( directory.FullName, "held.json" ), [], TestPreferences.Default.StringArray );
            var other = new PreferenceStore<string[]>( Path.Combine( directory.FullName, "other.json" ), [], TestPreferences.Default.StringArray );
            var holding = held.UpdateAsync( value =>
            {
                entered.Set();
                release.Wait( PreferenceStoreBlockedTimeout );
                return [ .. value, "held" ];
            },
                CancellationToken.None );
            Check( entered.Wait( PreferenceStoreBlockedTimeout ), "The first store never started its update." );
            var writing = Task.Run( () => other.Write( [ "other" ] ) );
            // #651 and #667. The other path must finish before the first lock is released. Clean up both tasks even on timeout.
            try
            {
                await writing.WaitAsync( PreferenceStoreBlockedTimeout );
            }
            finally
            {
                release.Set();
                await Task.WhenAll( writing, holding );
            }
            Check( other.Read().SequenceEqual( [ "other" ] ) && held.Read().SequenceEqual( [ "held" ] ),
                "A store waited for an update of a store at another path." );
        } );
    }
}
