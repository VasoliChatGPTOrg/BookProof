using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Vipl.BookProof.App.Files;

internal sealed record PdfSourceInfo( int Count, string Identity );

internal sealed class WorkspaceFiles( PdfCacheOptions pdf )
{
    internal static Task<Book> ReadBookAsync( string path, CancellationToken cancellationToken )
        => Task.Run( () => Book.LoadAsync( path, cancellationToken ), cancellationToken );

    internal async Task<( ReviewProject Project, PdfSourceInfo? Pdf )> ReadProjectAsync( string path, CancellationToken cancellationToken )
    {
        var project = await Task.Run( () => ReviewProject.LoadAsync( path, cancellationToken ), cancellationToken ).ConfigureAwait(false);
        var prepared = project.PdfContent.IsDefault ? null : await PreparePdfAsync( project.PdfContent, cancellationToken ).ConfigureAwait(false);
        return ( project, prepared );
    }

    internal async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadPdfAsync( string path, CancellationToken cancellationToken )
    {
        ValidatePdfSize( new FileInfo( path ).Length );
        var content = ImmutableCollectionsMarshal.AsImmutableArray( await File.ReadAllBytesAsync( path, cancellationToken ).ConfigureAwait(false) );
        return ( content, await PreparePdfAsync( content, cancellationToken ).ConfigureAwait(false) );
    }

    internal Task<PdfSourceInfo> PreparePdfAsync( ImmutableArray<byte> content, CancellationToken cancellationToken )
    {
        ValidatePdfSize( content.Length );
        return Task.Run( () =>
        {
            using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( content )!, writable: false );
            var count = PdfRasterizer.PageCount( stream );
            cancellationToken.ThrowIfCancellationRequested();
            if ( count < 1 )
            {
                throw new InvalidDataException( UiText.PDFHasNoReadablePages );
            }

            var identity = Convert.ToHexString( SHA256.HashData( content.AsSpan() ) );
            return new PdfSourceInfo( count, identity );
        },
            cancellationToken );
    }

    private void ValidatePdfSize( long length )
    {
        const long bytesPerMiB = 1024 * 1024;
        if ( length > pdf.MaximumInputMiB * bytesPerMiB )
        {
            throw new InvalidDataException( UiText.Format( UiText.PDFExceedsTheMiBLimit, pdf.MaximumInputMiB ) );
        }
    }
}
