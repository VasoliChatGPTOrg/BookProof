using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// Paper sizes a person keeps for every project, by identifier, in a preference file. The list stays as it was when it cannot be saved.
/// </summary>
/// <param name="path">The preference file.</param>
/// <param name="known">The identifiers of a list that may be kept; what a file holds may name a format the catalog no longer has.</param>
public abstract class StoredPapers( string path, Func<string[], string[]> known )
{
    private readonly PreferenceStore<string[]> _store = new( path, [], PrintPreferenceJson.Default.StringArray, normalize: known );

    public IReadOnlyList<string> Ids => _store.Current;

    protected void Keep( string[] ids ) => _store.TryWrite( ids );
}
