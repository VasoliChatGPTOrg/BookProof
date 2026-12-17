using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Lexicon;

/// <summary>Shows a lookup and returns the dictionary action the user chose, if any.</summary>
public interface IDictionaryLookupDialogs
{
    Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request );
}

public sealed class DictionaryLookupDialogs : IDictionaryLookupDialogs
{
    public Task<DictionaryLookupChoice?> DictionaryLookupAsync( IContentCommandHost host, DictionaryLookupRequest request ) => host.ShowAsync<DictionaryLookupChoice?>( new DictionaryLookupView( request ) );
}
