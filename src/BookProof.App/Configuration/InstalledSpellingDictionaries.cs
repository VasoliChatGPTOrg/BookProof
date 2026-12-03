namespace Vipl.BookProof.App.Configuration;

internal sealed class InstalledSpellingDictionaries( StudioAppearance appearance )
{
    internal const string DirectoryName = "spelling";

    internal string Root => Path.Combine( Path.GetDirectoryName( appearance.SettingsPath )!, DirectoryName );

    internal SpellingLexicons Load( CancellationToken ct )
    {
        var dictionaries = new List<ProofingDictionaryImport>();
        try
        {
            foreach ( var path in Directory.EnumerateFiles( Root, "*" + ProofingDictionaryFile.FileExtension ) )
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var stream = File.OpenRead( path );
                    if ( stream.Length is > 0 and <= ProofingDictionaryFile.MaximumBytes )
                    {
                        var bytes = new byte[ ( int ) stream.Length ];
                        stream.ReadExactly( bytes );
                        dictionaries.Add( ProofingDictionaryFile.Parse( bytes ) );
                    }
                }
                catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or InvalidDataException )
                {
                    // A damaged or inaccessible file does not prevent loading the other languages.
                }
            }
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException )
        {
            // The optional provider directory may be absent or unreadable.
        }
        return new( dictionaries );
    }
}
