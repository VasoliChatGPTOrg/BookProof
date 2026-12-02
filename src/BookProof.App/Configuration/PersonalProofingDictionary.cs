using System.Text.Json;

namespace BookProof.App.Configuration;

internal sealed class PersonalProofingDictionary( string path )
{
    private static readonly SemaphoreSlim Gate = new( 1, 1 );
    private IReadOnlyList<ProofingTerm> _current = LoadBestEffort( path );

    internal string SettingsPath => path;

    internal IReadOnlyList<ProofingTerm> Current => Volatile.Read( ref _current );

    internal Task<IReadOnlyList<ProofingTerm>> RefreshAsync( CancellationToken ct ) => RunAsync( () =>
    {
        var terms = Load( path );
        ct.ThrowIfCancellationRequested();
        Volatile.Write( ref _current, terms );
        return terms;
    }, ct );

    internal Task ReplaceAsync( IReadOnlyList<ProofingTerm> before, IReadOnlyList<ProofingTerm> after, CancellationToken ct )
    {
        var expected = before.ToImmutableArray();
        var updated = after.ToImmutableArray();
        return RunAsync( () =>
        {
            Directory.CreateDirectory( Path.GetDirectoryName( path )! );
            using var edit = new FileStream( path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None );
            if ( !Load( path ).SequenceEqual( expected ) )
            {
                throw new InvalidDataException( UiText.PersonalDictionaryChanged );
            }

            ct.ThrowIfCancellationRequested();
            PreferenceFile.WriteJson( path, updated );
            Volatile.Write( ref _current, updated );
            return updated;
        },
            ct );
    }

    private static async Task<T> RunAsync<T>( Func<T> work, CancellationToken ct )
    {
        await Gate.WaitAsync( ct ).ConfigureAwait( false );
        try
        {
            return await Task.Run( work, ct ).ConfigureAwait( false );
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IReadOnlyList<ProofingTerm> LoadBestEffort( string file )
    {
        try
        {
            return Load( file );
        }
        catch ( Exception exception ) when ( exception is IOException or JsonException or UnauthorizedAccessException )
        {
            return [];
        }
    }

    private static IReadOnlyList<ProofingTerm> Load( string file ) => File.Exists( file )
        ? ProofingTerm.Restore( JsonSerializer.Deserialize<ProofingTerm[]>( File.ReadAllText( file ) ) ).ToImmutableArray() : ImmutableArray<ProofingTerm>.Empty;
}
