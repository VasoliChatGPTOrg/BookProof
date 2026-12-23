using System.Collections.Immutable;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Lexicon;

/// <summary>Whether a click on a word looks it up, and the language to look words up in when it is not the one of the text.</summary>
public sealed record DictionaryReadingChoices( bool OnClick = true, string? Language = null );

/// <summary>How the reader looks words up while reading (#440). The choices are saved, and every window of the application shares them.</summary>
public sealed class DictionaryReading( IWorkspacePreferences preferences, LexicalDictionaryLibrary library )
{
    private readonly PreferenceStore<DictionaryReadingChoices> _store = new(
        preferences.PathFor( DictionaryPreferenceJson.ReadingFile ), new(), DictionaryPreferenceJson.Default.DictionaryReadingChoices );

    public bool OnClick => _store.Current.OnClick;

    public string? Language => _store.Current.Language;

    /// <summary>The languages on offer: those of the imported dictionaries and the one chosen before, each by its primary tag.</summary>
    public ImmutableArray<string> Languages =>
    [
        .. library.Sources
            .Select( source => LexicalLookup.Primary( source.Language ) )
            .Append( Language )
            .OfType<string>()
            .Distinct( StringComparer.Ordinal )
            .Order( StringComparer.Ordinal )
    ];

    public void ChooseOnClick( bool onClick ) => _store.Update( choices => choices with
    {
        OnClick = onClick
    } );

    public void ChooseLanguage( string? language ) => _store.Update( choices => choices with
    {
        Language = language
    } );
}
