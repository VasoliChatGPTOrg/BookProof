namespace BookProof.Core;

/// <summary>Writes a reviewed EPUB copy without replacing a known input or project.</summary>
public static class EpubExport
{
    public static string ValidateDestination( Book revision, string destination, IEnumerable<string?> protectedPaths )
    {
        if ( ! revision.IsEpub )
        {
            throw new InvalidOperationException( "Export EPUB requires a revision EPUB." );
        }

        var full = Path.GetFullPath( destination );
        if ( ! Path.GetExtension( full ).Equals( ".epub", StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( "Choose an .epub destination for the reviewed copy." );
        }

        OutputFile.ProtectInputs( full, protectedPaths.Append( revision.SourcePath ),
                    "Export must create a separate reviewed copy. Choose a different path from the original, revision, PDF, or project input." );
        return full;
    }

    public static async Task WriteCopyAsync( Book revision, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray( );
        var path = ValidateDestination( revision, destination, inputs );
        var bytes = await revision.ExportBytesAsync( ct );
        await OutputFile.WriteAsync( path, stream=>stream.WriteAsync( bytes, ct ).AsTask( ),
            ( )=>ValidateDestination( revision, path, inputs ), ct );
    }
}
