using Vipl.BookProof.Preferences;
using Vipl.BookProof.SourceModel;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

// #667 and #581. The saved list of dictionaries belongs to this module and needs no window, so these checks moved here from
// GuiSuite.DictionaryLookup with the same assertions.
public sealed partial class LexiconChecks
{
    // #653 and #440: restarting from legacy preferences must not import a single dictionary twice through path aliases.
    [ Fact( DisplayName = "Dictionary preferences load one copy of an aliased dictionary after restart" ) ]
    public async Task LoadsAliasedDictionaryOnce() => await InLexiconFolder( async folder =>
    {
        SavedPreferences preferences = new( Path.Combine( folder, "appearance.json" ) );
        var path = WriteStarDict( folder, "bilingual", [ ( "bank", [ .. "land beside a river"u8 ] ) ] );
        var alias = Path.Combine( folder, ".", Path.GetFileName( path ) );
        DictionaryPreferenceFile settings = new( preferences );
        Assert.Equal( Path.Combine( folder, "lexical-dictionaries.json" ), settings.SettingsPath );
        Assert.True( settings.TryWrite( [ new( path, "en" ), new( alias, "sr" ) ] ), "Could not save the existing dictionary preferences" );

        LexicalDictionaryLibrary library = new( new DictionaryPreferenceFile( preferences ), LanguageTag.Normalize );
        Assert.True( await library.LoadAsync( TestContext.Current.CancellationToken ) is { Available: [ { Info.Language: "en" } ], Unavailable.IsEmpty: true },
            "The first saved language was lost or the dictionary was loaded more than once" );
        Assert.True( library.Remove( alias ) && new DictionaryPreferenceFile( preferences ).Current.Count == 0 && File.Exists( path ),
            "Removing by alias must forget the source without deleting the dictionary" );
    } );

    // #440 and #653. Distinct workspace stores cache the same preference file. Repeat
    // the 435f5b07 protection with a real second writer and the shared settings lock.
    [ Fact( DisplayName = "Dictionary preferences retain another window's additions and replacement language" ) ]
    public async Task KeepsOtherWindowsSources() => await InLexiconFolder( async folder =>
    {
        SavedPreferences preferences = new( Path.Combine( folder, "appearance.json" ) );
        DictionaryPreferenceFile first = new( preferences ), second = new( preferences );
        LexicalDictionarySource selected = new( Path.Combine( folder, "first.ifo" ), "en" );
        LexicalDictionarySource extra = new( Path.Combine( folder, "second.ifo" ), "sr" );
        Assert.True( first.TryWrite( [ selected ] ) );
        LexicalDictionaryLibrary library = new( first, LanguageTag.Normalize );
        Assert.True( second.TryWrite( [ selected, extra ] ) );
        Assert.True( library.Remove( selected.Path ) );
        Assert.Equal( [ extra ], new DictionaryPreferenceFile( preferences ).Current );

        await using ( PreferenceFile.LockForUpdate( first.SettingsPath ) )
        {
            Assert.False( library.Remove( extra.Path ) );
            Assert.Equal( [ extra ], library.Sources );
        }
        Assert.Equal( [ extra ], new DictionaryPreferenceFile( preferences ).Current );

        var replacement = extra with
        {
            Language = "de"
        };
        Assert.True( second.TryWrite( [ replacement ] ) );
        var saved = await File.ReadAllBytesAsync( first.SettingsPath, TestContext.Current.CancellationToken );
        Assert.False( library.Remove( extra.Path ) );
        Assert.Equal( [ replacement ], library.Sources );
        Assert.Equal( saved, await File.ReadAllBytesAsync( first.SettingsPath, TestContext.Current.CancellationToken ) );

        const string damaged = "[{";
        await File.WriteAllTextAsync( first.SettingsPath, damaged, TestContext.Current.CancellationToken );
        Assert.False( first.TryWrite( [ selected ] ) );
        Assert.Equal( [ replacement ], first.Current );
        Assert.Equal( damaged, await File.ReadAllTextAsync( first.SettingsPath, TestContext.Current.CancellationToken ) );
    } );

    private sealed record SavedPreferences( string SettingsPath ) : IWorkspacePreferences;
}
