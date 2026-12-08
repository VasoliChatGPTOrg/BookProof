namespace Vipl.BookProof.App.Configuration;

/// <summary>
/// The person's own proofing terms, shared by every project. A missing or damaged file reads as no terms; a replacement is
/// refused when the file no longer holds the terms the change started from.
/// </summary>
internal sealed class PersonalProofingDictionary( string path )
{
    private readonly PreferenceStore<ImmutableArray<ProofingTerm>> _store = new( path,
        [],
        PreferenceJson.Default.ImmutableArrayProofingTerm,
        terms => !terms.IsDefault,
        terms => [ .. ProofingTerm.Restore( terms ) ],
        SavedEntries.ForEntries<ProofingTerm>( PreferenceJson.Default.Options ) );

    internal string SettingsPath => _store.FilePath;

    internal IReadOnlyList<ProofingTerm> Current => _store.Current;

    internal Task StartLoading() => _store.StartLoading();

    internal async Task<IReadOnlyList<ProofingTerm>> RefreshAsync( CancellationToken ct ) => await _store.ReadAsync( ct ).ConfigureAwait( false );

    internal Task ReplaceAsync( IReadOnlyList<ProofingTerm> before, IReadOnlyList<ProofingTerm> after, CancellationToken ct )
    {
        var expected = before.ToImmutableArray();
        var updated = after.ToImmutableArray();
        return _store.UpdateAsync( stored => stored.SequenceEqual( expected ) ? updated : throw new InvalidDataException( UiText.PersonalDictionaryChanged ), ct );
    }
}
