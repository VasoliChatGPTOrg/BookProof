using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia.Platform.Storage;

namespace BookProof.App.Files;

internal sealed record PdfSourceInfo( int Count, string Identity );

internal sealed class WorkspaceFiles( PdfCacheOptions pdf )
{
    internal async Task<string?> PickAsync( IStorageProvider storage, string title, string[] patterns )
    {
        var picked = await storage.OpenFilePickerAsync( new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [ new( title )
            {
                Patterns = patterns
            } ]
        } );
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }

    internal async Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
        => ( await storage.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( pattern )
            {
                Patterns = [ pattern ]
            } ]
        } ) )?.TryGetLocalPath();

    internal Task<Book> ReadBookAsync( string path, CancellationToken cancellationToken )
        => Task.Run( () => Book.LoadAsync( path, cancellationToken ), cancellationToken );

    internal async Task<( ReviewProject Project, PdfSourceInfo? Pdf )> ReadProjectAsync( string path, CancellationToken cancellationToken )
    {
        var project = await Task.Run( () => ReviewProject.LoadAsync( path, cancellationToken ), cancellationToken );
        var prepared = project.PdfContent.IsDefault ? null : await PreparePdfAsync( project.PdfContent, cancellationToken );
        return ( project, prepared );
    }

    internal async Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )> ReadPdfAsync( string path, CancellationToken cancellationToken )
    {
        ValidatePdfSize( new FileInfo( path ).Length );
        var content = ImmutableCollectionsMarshal.AsImmutableArray( await File.ReadAllBytesAsync( path, cancellationToken ) );
        return ( content, await PreparePdfAsync( content, cancellationToken ) );
    }

    internal Task<PdfSourceInfo> PreparePdfAsync( ImmutableArray<byte> content, CancellationToken cancellationToken )
    {
        ValidatePdfSize( content.Length );
        return Task.Run( () =>
        {
            using var stream = new MemoryStream( ImmutableCollectionsMarshal.AsArray( content )!, writable: false );
            var count = PDFtoImage.Conversion.GetPageCount( stream );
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
        const long BytesPerMiB = 1024 * 1024;
        if ( length > pdf.MaximumInputMiB * BytesPerMiB )
        {
            throw new InvalidDataException( UiText.Format( UiText.PDFExceedsTheMiBLimit, pdf.MaximumInputMiB ) );
        }
    }
}
