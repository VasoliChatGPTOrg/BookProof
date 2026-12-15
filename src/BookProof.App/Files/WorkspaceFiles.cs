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
        var project = await Task.Run( () => ReviewProject.LoadAsync( path, cancellationToken ), cancellationToken );

        // Core carries the saved rules files and automation plan as text; their owner drops one that no longer reads (#585, #598).
        SavedRuleFiles.Restore( project.Workspace );

        // The same holds for the print profile: its owner rereads it and drops one that no longer reads (#444, #649).
        PrintProfileFile.RestoreSaved( project.Workspace );
        var prepared = project.PdfContent.IsDefault ? null : await PreparePdfAsync( project.PdfContent, cancellationToken );
        return ( project, prepared );
    }

    internal async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadPdfAsync( string path, CancellationToken cancellationToken )
    {
        await using var file = File.OpenRead( path );
        return await ReadPdfAsync( file, cancellationToken );
    }

    /// <summary>Reads a scan from a file or a browser blob, refusing one over the size limit before reading it when its length is known.</summary>
    internal async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadPdfAsync( Stream source, CancellationToken cancellationToken )
    {
        byte[] bytes;
        if ( source.CanSeek )
        {
            ValidatePdfSize( source.Length );
            bytes = new byte[ source.Length ];
            await source.ReadExactlyAsync( bytes, cancellationToken );
        }
        else
        {
            using MemoryStream copy = new();
            await source.CopyToAsync( copy, cancellationToken );
            bytes = copy.ToArray();
        }

        var content = ImmutableCollectionsMarshal.AsImmutableArray( bytes );
        return ( content, await PreparePdfAsync( content, cancellationToken ) );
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

    /// <summary>
    /// The largest scan a browser tab opens. Its WebAssembly memory ends at 2 GiB and a scan costs about three times its
    /// size there: 300 MiB peaked at 1.33 GiB, while 500 MiB stopped the .NET runtime and lost the session (#572,
    /// docs/PLATFORMS.md). Refusing the file keeps the workspace and its drafts.
    /// </summary>
    private const int BrowserMaximumInputMiB = 256;

    private int MaximumInputMiB => OperatingSystem.IsBrowser() ? Math.Min( pdf.MaximumInputMiB, BrowserMaximumInputMiB ) : pdf.MaximumInputMiB;

    private void ValidatePdfSize( long length )
    {
        const long bytesPerMiB = 1024 * 1024;
        if ( length > MaximumInputMiB * bytesPerMiB )
        {
            throw new InvalidDataException( UiText.Format( UiText.PDFExceedsTheMiBLimit, MaximumInputMiB ) );
        }
    }
}
