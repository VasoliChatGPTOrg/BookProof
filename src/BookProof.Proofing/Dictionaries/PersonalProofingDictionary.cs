using System.Text.Json.Serialization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Proofing;

[ JsonSerializable( typeof( ImmutableArray<ProofingTerm> ) ) ]
internal sealed partial class ProofingPreferenceJson : JsonSerializerContext;

/// <summary>
/// The person's own proofing terms, shared by every project. A missing or damaged file reads as no terms; a replacement is
/// refused when the file no longer holds the terms the change started from.
/// </summary>
public sealed class PersonalProofingDictionary( string path )
{
    private readonly PreferenceStore<ImmutableArray<ProofingTerm>> _store = new( path,
        [],
        ProofingPreferenceJson.Default.ImmutableArrayProofingTerm,
        terms => !terms.IsDefault,
        terms => [ .. ProofingTerm.Restore( terms ) ],
        SavedEntries.ForEntries<ProofingTerm>( ProofingPreferenceJson.Default.Options ) );

    public string SettingsPath => _store.FilePath;

    public IReadOnlyList<ProofingTerm> Current => _store.Current;

    public Task StartLoading() => _store.StartLoading();

    public async Task<IReadOnlyList<ProofingTerm>> RefreshAsync( CancellationToken ct ) => await _store.ReadAsync( ct ).ConfigureAwait( false );

    public Task ReplaceAsync( IReadOnlyList<ProofingTerm> before, IReadOnlyList<ProofingTerm> after, CancellationToken ct )
    {
        var expected = before.ToImmutableArray();
        var updated = after.ToImmutableArray();
        return _store.UpdateAsync( stored => stored.SequenceEqual( expected ) ? updated : throw new InvalidDataException( ProofingText.PersonalDictionaryChanged ), ct );
    }
}
