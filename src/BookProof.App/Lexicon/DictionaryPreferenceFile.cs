using System.Text.Json.Serialization;
using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Lexicon;

[ JsonSerializable( typeof( LexicalDictionarySource[] ) ) ]
internal sealed partial class DictionaryPreferenceJson : JsonSerializerContext;

/// <summary>Persists the library's source list as a user preference with the established path and JSON shape.</summary>
internal sealed class DictionaryPreferenceFile( StudioAppearance appearance ) : ILexicalDictionarySourceStore
{
    private const string SettingsFileName = "lexical-dictionaries.json";

    private readonly PreferenceStore<LexicalDictionarySource[]> _store = new(
        Path.Combine( Path.GetDirectoryName( appearance.SettingsPath )!, SettingsFileName ), [],
        DictionaryPreferenceJson.Default.LexicalDictionarySourceArray, normalize: Distinct );

    internal string SettingsPath => _store.FilePath;

    public IReadOnlyList<LexicalDictionarySource> Current => _store.Current;

    public bool TryWrite( LexicalDictionarySource[] sources ) => _store.TryWrite( sources );

    private static LexicalDictionarySource[] Distinct( LexicalDictionarySource[] sources ) => [ .. sources
        .Where( source => source is not null && !string.IsNullOrWhiteSpace( source.Path ) )
        .DistinctBy( source => source.Path, StringComparer.Ordinal ) ];
}
