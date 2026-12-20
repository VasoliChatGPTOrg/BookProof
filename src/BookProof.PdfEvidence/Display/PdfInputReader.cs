using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Vipl.BookProof.PdfEvidence;

public sealed record PdfSourceInfo( int Count, string Identity );

/// <summary>Reads a bounded scan, counts its pages and computes the identity used by evidence and alignment.</summary>
public sealed class PdfInputReader( PdfCacheOptions pdf )
{
    public async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadAsync( string path, CancellationToken cancellationToken )
    {
        await using var file = File.OpenRead( path );
        return await ReadAsync( file, cancellationToken );
    }

    /// <summary>Reads a scan from a file or a browser blob, refusing one over the size limit before reading it when its length is known.</summary>
    public async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadAsync( Stream source, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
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
            // A browser stream may not expose Length. Read at most one byte past the limit and never append it.
            var chunk = new byte[ 64 * 1024 ];
            while ( true )
            {
                cancellationToken.ThrowIfCancellationRequested();
                var requested = ( int ) Math.Min( chunk.Length, MaximumBytes - copy.Length + 1 );
                var read = await source.ReadAsync( chunk.AsMemory( 0, requested ), cancellationToken );
                if ( read == 0 )
                    break;
                ValidatePdfSize( copy.Length + read );
                await copy.WriteAsync( chunk.AsMemory( 0, read ), cancellationToken );
            }
            bytes = copy.ToArray();
        }

        var content = ImmutableCollectionsMarshal.AsImmutableArray( bytes );
        return ( content, await PrepareAsync( content, cancellationToken ) );
    }

    public Task<PdfSourceInfo> PrepareAsync( ImmutableArray<byte> content, CancellationToken cancellationToken )
    {
        ValidatePdfSize( content.Length );
        return Task.Run( () =>
        {
            using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( content )!, writable: false );
            var count = PdfRasterizer.PageCount( stream );
            cancellationToken.ThrowIfCancellationRequested();
            if ( count < 1 )
            {
                throw new InvalidDataException( PdfEvidenceText.PDFHasNoReadablePages );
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

    private long MaximumBytes => MaximumInputMiB * 1024L * 1024;

    private void ValidatePdfSize( long length )
    {
        if ( length > MaximumBytes )
        {
            throw new InvalidDataException( ControlsText.Format( PdfEvidenceText.PDFExceedsTheMiBLimit, MaximumInputMiB ) );
        }
    }
}
