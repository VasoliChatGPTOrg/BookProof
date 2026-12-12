using System.Text.Json;

namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
{
    // #653 and #440: read the desktop's original JSON without losing missing entries or loading aliases twice.
    private static Task SavedSources( string folder )
    {
        const string legacy = """
            [null,{"Path":" ","Language":null},{"Path":"missing.ifo","Language":null},{"Path":"missing.ifo","Language":"en"}]
            """;
        var type = DictionaryPreferenceJson.Default.LexicalDictionarySourceArray;
        var saved = JsonSerializer.Deserialize( legacy, type )!;
        var kept = LexicalDictionaryLibrary.NormalizeSources( saved );
        Check( DictionaryPreferenceJson.SettingsFile == "lexical-dictionaries.json" );
        Check( JsonSerializer.Serialize( kept, type ) == """[{"Path":"missing.ifo","Language":null}]""" );

        var first = new LexicalDictionarySource( Path.Combine( folder, ".", "one.ifo" ), "en" );
        var alias = new LexicalDictionarySource( Path.Combine( folder, "one.ifo" ), "de" );
        var differentCase = new LexicalDictionarySource( Path.Combine( folder, "ONE.ifo" ), "sr" );
        var sources = LexicalDictionaryLibrary.NormalizeSources( [ first, .. kept, alias, differentCase ] );
        Check( sources.Length == ( OperatingSystem.IsWindows() ? 2 : 3 ) );
        Check( sources[ 0 ] == first && sources[ 1 ] == kept[ 0 ] );
        if ( !OperatingSystem.IsWindows() )
        {
            Check( sources[ 2 ] == differentCase );
        }
        return Task.CompletedTask;
    }
}
