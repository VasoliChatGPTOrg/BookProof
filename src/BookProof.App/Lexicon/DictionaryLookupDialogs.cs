using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>Shows a lookup and returns the dictionary action the user chose, if any.</summary>
internal interface IDictionaryLookupDialogs
{
    Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request );
}

internal sealed class DictionaryLookupDialogs : IDictionaryLookupDialogs
{
    public Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request ) => host.ShowAsync<DictionaryLookupChoice?>( new DictionaryLookupView( request ) );
}
