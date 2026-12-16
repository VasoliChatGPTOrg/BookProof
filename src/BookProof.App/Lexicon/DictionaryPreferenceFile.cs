using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>Persists the library's source list as a user preference with the established path and JSON shape.</summary>
internal sealed class DictionaryPreferenceFile( IWorkspacePreferences preferences ) : ILexicalDictionarySourceStore
{
    private readonly PreferenceStore<LexicalDictionarySource[]> _store = new(
        Path.Combine( Path.GetDirectoryName( preferences.SettingsPath )!, DictionaryPreferenceJson.SettingsFile ), [],
        DictionaryPreferenceJson.Default.LexicalDictionarySourceArray, normalize: LexicalDictionaryLibrary.NormalizeSources );

    internal string SettingsPath => _store.FilePath;

    public IReadOnlyList<LexicalDictionarySource> Current => _store.Current;

    public bool TryWrite( LexicalDictionarySource[] sources ) => TryUpdate( _ => sources );

    public bool TryUpdate( Func<IReadOnlyList<LexicalDictionarySource>, LexicalDictionarySource[]?> change ) => _store.TryUpdate( change );
}
