

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    [ AvaloniaFact( DisplayName = "Every preference store reads a missing, a damaged and a refused file as its fallback" ) ]
    public void CheckPreferenceFallbacks()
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
            Assert.True( new RecentWorkspaceFiles( Prepared( "recent-files.json" ) ).Read().Length == 0, $"Recent files read a {state} file." );
            Assert.True( new NamedLayoutStore( Prepared( "layouts.json" ) ).Read( [] ).IsEmpty, $"Saved layouts read a {state} file." );
            Assert.True( personal.Current.Count == 0 && refreshed.Result.Count == 0, $"The personal dictionary read a {state} file." );
            Assert.True( new ReadingPreferenceStore( Prepared( "reading.json" ) ).Current == new ReadingPreferences(), $"Reading settings read a {state} file." );
            Assert.True( new StudioAppearance( Prepared( "appearance.json" ) ).Saved == AppearancePreference.System, $"The appearance read a {state} file." );
            Assert.True( new InterfaceLanguageSetting( Prepared( "interface-language.json" ) ).Saved == InterfaceLanguage.System,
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
