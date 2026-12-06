namespace Vipl.BookProof.Core;

/// <summary>Writes a reviewed EPUB copy without replacing a known input or project.</summary>
public static class EpubExport
{
    public static string ValidateDestination( Book revision, string destination, IEnumerable<string?> protectedPaths )
    {
        if ( !revision.IsEpub )
        {
            throw new BookOperationRefusedException( ErrorText.ExportEPUBRequiresARevisionEPUB );
        }

        var full = Path.GetFullPath( destination );
        if ( !Path.GetExtension( full ).Equals( EpubFormat.Extension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( ErrorText.ChooseAnEpubDestinationForTheReviewedCopy );
        }

        OutputFile.ProtectInputs( full, protectedPaths.Append( revision.SourcePath ),
            ErrorText.ExportMustCreateASeparateReviewedCopyChooseA );
        return full;
    }

    public static async Task WriteCopyAsync( Book revision, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        var path = ValidateDestination( revision, destination, inputs );
        var bytes = await revision.ExportBytesAsync( ct ).ConfigureAwait( false );
        await OutputFile.WriteAsync( path, stream => stream.WriteAsync( bytes, ct ).AsTask(),
            () => ValidateDestination( revision, path, inputs ), ct ).ConfigureAwait( false );
    }
}
