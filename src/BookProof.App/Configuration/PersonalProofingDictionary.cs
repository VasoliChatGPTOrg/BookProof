using System.Text.Json;

namespace BookProof.App.Configuration;

internal sealed class PersonalProofingDictionary( string path )
{
    private static readonly Lock Gate = new();

    internal string SettingsPath => path;

    internal IReadOnlyList<ProofingTerm> Current { get; private set; } = LoadBestEffort( path );

    internal IReadOnlyList<ProofingTerm> Refresh() => Current = Load( path );

    internal void Replace( IReadOnlyList<ProofingTerm> before, IReadOnlyList<ProofingTerm> after )
    {
        lock ( Gate )
        {
            Directory.CreateDirectory( Path.GetDirectoryName( path )! );
            using var edit = new FileStream( path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None );
            if ( !Load( path ).SequenceEqual( before ) )
            {
                throw new InvalidDataException( UiText.PersonalDictionaryChanged );
            }
            PreferenceFile.WriteJson( path, after );
            Current = [ .. after ];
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
        ? ProofingTerm.Restore( JsonSerializer.Deserialize<ProofingTerm[]>( File.ReadAllText( file ) ) ) : [];
}
