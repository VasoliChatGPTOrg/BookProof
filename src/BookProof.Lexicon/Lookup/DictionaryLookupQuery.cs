using System.Collections.Immutable;

namespace Vipl.BookProof.Lexicon;

/// <summary>The current form input. Keep the reader's spelling across actions and trim the optional language once.</summary>
public sealed class DictionaryLookupQuery( string? word, string? language )
{
    private string Word { get; } = word ?? "";
    private string? Language { get; } = string.IsNullOrWhiteSpace( language ) ? null : language.Trim();

    /// <summary>Only checks the address. Opening it requires an explicit choice in the lookup workflow.</summary>
    public bool CanOpenOnline => OnlineLexicalLookup.Address( Word, Language ) is not null;

    public DictionaryLookupChoice Choose( DictionaryLookupAction action, string? path = null ) => new( action, Word, Language, path );

    /// <summary>Present every matching article in match order, including the origin and any failures.</summary>
    public ( string Status, ImmutableArray<string> Articles ) LookUp( LexicalDictionaries dictionaries, Func<string, string?> otherSerbianScript )
    {
        var result = Find( dictionaries, otherSerbianScript );
        return ( DictionaryLookupText.Status( result ), [ .. result.Matches.Select( DictionaryLookupText.Row ) ] );
    }

    public LexicalLookupResult Find( LexicalDictionaries dictionaries, Func<string, string?> otherSerbianScript ) =>
        LexicalLookup.Find( dictionaries.Available, Word, Language, otherSerbianScript );
}
