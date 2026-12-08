
namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>How long a store operation may take before the test treats it as blocked by another store.</summary>
    private static readonly TimeSpan PreferenceStoreBlockedTimeout = TimeSpan.FromSeconds( 10 );

    private void PreferenceStoreChecks()
    {
        Test( "Every preference store reads a missing, a damaged and a refused file as its fallback", CheckPreferenceFallbacks );

        Test( "Constructing a preference store reads nothing and its first load runs off the calling thread",
            () =>
        {
            var path = Path.Combine( TempDirectory, "first-load.json" );
            int? loadingThread = null;
            var store = new PreferenceStore<string[]>( path, [], PreferenceJson.Default.StringArray, normalize: value =>
            {
                loadingThread = Environment.CurrentManagedThreadId;
                return value;
            } );
            PreferenceFile.WriteJson( path, new[] { "written after construction" }, PreferenceJson.Default.StringArray );
            Check( store.Current.SequenceEqual( [ "written after construction" ] ), "The store read its file while it was constructed." );
            Check( loadingThread is { } thread && thread != Environment.CurrentManagedThreadId, "The first load ran on the thread that asked for the value." );
        } );

        Test( "Preference stores at different paths do not wait for each other",
            () =>
        {
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var held = new PreferenceStore<string[]>( Path.Combine( TempDirectory, "held.json" ), [], PreferenceJson.Default.StringArray );
            var other = new PreferenceStore<string[]>( Path.Combine( TempDirectory, "other.json" ), [], PreferenceJson.Default.StringArray );
            var holding = held.UpdateAsync( value =>
            {
                entered.Set();
                release.Wait( PreferenceStoreBlockedTimeout );
                return [ .. value, "held" ];
            },
                CancellationToken.None );
            Check( entered.Wait( PreferenceStoreBlockedTimeout ), "The first store never started its update." );
            var writing = Task.Run( () => other.Write( [ "other" ] ) );
            var independent = writing.Wait( PreferenceStoreBlockedTimeout );
            release.Set();
            Pump( holding );
            Check( independent && other.Read().SequenceEqual( [ "other" ] ) && held.Read().SequenceEqual( [ "held" ] ),
                "A store waited for an update of a store at another path." );
        } );
    }

    private void CheckPreferenceFallbacks()
    {
        var directory = Path.Combine( TempDirectory, "preference-fallbacks" );
        foreach ( var ( state, content ) in new[]
        {
            ( "missing", null ), ( "damaged", "{ not json" ), ( "refused", "42" )
        } )
        {
            Directory.CreateDirectory( directory );

            var personal = new PersonalProofingDictionary( Prepared( "proofing-dictionary.json" ) );
            var refreshed = personal.RefreshAsync( CancellationToken.None );
            Pump( refreshed );
            Check( new RecentWorkspaceFiles( Prepared( "recent-files.json" ) ).Read().Length == 0, $"Recent files read a {state} file." );
            Check( new NamedLayoutStore( Prepared( "layouts.json" ) ).Read( [] ).IsEmpty, $"Saved layouts read a {state} file." );
            Check( personal.Current.Count == 0 && refreshed.Result.Count == 0, $"The personal dictionary read a {state} file." );
            Check( new ReadingPreferenceStore( Prepared( "reading.json" ) ).Current == new ReadingPreferences(), $"Reading settings read a {state} file." );
            Check( new StudioAppearance( Prepared( "appearance.json" ) ).Saved == AppearancePreference.System, $"The appearance read a {state} file." );
            Check( new InterfaceLanguageSetting( Prepared( "interface-language.json" ) ).Saved == InterfaceLanguage.System,
                $"The interface language read a {state} file." );
            continue;

            string Prepared( string name )
            {
                var path = Path.Combine( directory, name );
                File.Delete( path );
                if ( content is not null )
                {
                    File.WriteAllText( path, content );
                }
                return path;
            }
        }
    }
}
