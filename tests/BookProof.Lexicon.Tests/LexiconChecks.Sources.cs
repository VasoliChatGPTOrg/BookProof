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

    // #440 and #653. A second window can change the saved list after the first loaded it.
    // Removal applies only to the displayed path and language, preserving unrelated additions.
    private static async Task SharedLibrary( string folder )
    {
        var path = WriteStarDict( folder, "shared", [ ( "reč", [ .. "word"u8 ] ) ] );
        LexicalDictionarySource english = new( Path.Combine( folder, "first.ifo" ), "en" );
        LexicalDictionarySource other = new( Path.Combine( folder, "second.ifo" ), "sr" );
        var store = new SharedSources( english );
        var library = new LexicalDictionaryLibrary( store, tag => tag );
        store.Latest = [ english, other ];
        Check( library.Remove( english.Path ) && library.Sources.SequenceEqual( [ other ] ) );

        var changed = other with
        {
            Language = "de"
        };
        store.Latest = [ changed ];
        Check( !library.Remove( other.Path ) && library.Sources.SequenceEqual( [ changed ] ) );
        Check( store.Writes == 1 );

        store.Latest = [ changed, english ];
        Check( await library.AddAsync( path, "sr", CancellationToken.None ) is not null );
        Check( library.Sources.SequenceEqual( [ changed, english, new( path, "sr" ) ] ) );
        Check( store.Writes == 2 );
    }

    private sealed class SharedSources( LexicalDictionarySource initial ) : ILexicalDictionarySourceStore
    {
        public IReadOnlyList<LexicalDictionarySource> Current { get; private set; } = [ initial ];
        internal LexicalDictionarySource[] Latest { get; set; } = [ initial ];
        internal int Writes { get; private set; }

        public bool TryWrite( LexicalDictionarySource[] sources )
        {
            Writes ++;
            Latest = sources;
            Current = sources;
            return true;
        }

        public bool TryUpdate( Func<IReadOnlyList<LexicalDictionarySource>, LexicalDictionarySource[]?> change )
        {
            Current = Latest;
            return change( Current ) is { } updated && TryWrite( updated );
        }
    }
}
