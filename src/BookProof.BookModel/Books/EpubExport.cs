using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

/// <summary>Writes a reviewed EPUB copy without replacing a known input or project.</summary>
public static class EpubExport
{
    public static string ValidateDestination( Book revision, string destination, IEnumerable<string?> protectedPaths )
    {
        if ( !revision.IsEpub )
        {
            throw new BookOperationRefusedException( BookModelErrors.ExportEPUBRequiresARevisionEPUB );
        }

        var full = Path.GetFullPath( destination );
        if ( !Path.GetExtension( full ).Equals( EpubFormat.Extension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( BookModelErrors.ChooseAnEpubDestinationForTheReviewedCopy );
        }

        OutputFile.ProtectInputs( full, protectedPaths.Append( revision.SourcePath ),
            BookModelErrors.ExportMustCreateASeparateReviewedCopyChooseA );
        return full;
    }

    public static Task WriteCopyAsync( Book revision, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default ) =>
        WriteBytesAsync( revision, destination, protectedPaths, () => revision.ExportBytesAsync( ct ), ct );

    /// <summary>Writes the EPUB bytes that <paramref name="export"/> produces from the revision, such as a copy with reference markers (#608).</summary>
    public static async Task WriteBytesAsync( Book revision, string destination, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        var path = ValidateDestination( revision, destination, inputs );
        var bytes = await export();
        await OutputFile.WriteAsync( path, stream => stream.WriteAsync( bytes, ct ).AsTask(),
            () => ValidateDestination( revision, path, inputs ), ct );
    }
}
