using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>Shows a lookup and returns the dictionary action the user chose, if any.</summary>
internal interface IDictionaryLookupDialogs
{
    Task<DictionaryLookupChoice?> DictionaryLookupAsync( Window owner, DictionaryLookupRequest request );
}

internal sealed class DictionaryLookupDialogs : IDictionaryLookupDialogs
{
    public Task<DictionaryLookupChoice?> DictionaryLookupAsync( Window owner, DictionaryLookupRequest request ) => new DictionaryLookupDialog( request ).ShowDialog<DictionaryLookupChoice?>( owner );
}
