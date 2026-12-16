using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Lexicon;

/// <summary>Persists the library's source list as a user preference with the established path and JSON shape.</summary>
public sealed class DictionaryPreferenceFile( IWorkspacePreferences preferences ) : ILexicalDictionarySourceStore
{
    private readonly PreferenceStore<LexicalDictionarySource[]> _store = new(
        preferences.PathFor( DictionaryPreferenceJson.SettingsFile ), [],
        DictionaryPreferenceJson.Default.LexicalDictionarySourceArray, normalize: LexicalDictionaryLibrary.NormalizeSources );

    public string SettingsPath => _store.FilePath;

    public IReadOnlyList<LexicalDictionarySource> Current => _store.Current;

    public bool TryWrite( LexicalDictionarySource[] sources ) => TryUpdate( _ => sources );

    public bool TryUpdate( Func<IReadOnlyList<LexicalDictionarySource>, LexicalDictionarySource[]?> change ) => _store.TryUpdate( change );
}
