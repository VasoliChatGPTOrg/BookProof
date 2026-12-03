namespace Vipl.BookProof.Core;

internal static class OutputFile
{
    private const int WriteBufferBytes = 81920;

    internal static void ProtectInputs( string path, IEnumerable<string?> inputs, string message )
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var resolved = ResolveLinks( Path.GetFullPath( path ) );
        if ( inputs.Where( input => !string.IsNullOrWhiteSpace( input ) )
            .Any( input => resolved.Equals( ResolveLinks( Path.GetFullPath( input! ) ), comparison ) ) )
        {
            throw new BookOperationRefusedException( message );
        }
    }

    internal static string ResolveLinks( string full )
    {
        var root = Path.GetPathRoot( full )!;
        var resolved = root;
        foreach ( var part in Path.GetRelativePath( root, full ).Split(
            [ Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar ], StringSplitOptions.RemoveEmptyEntries ) )
        {
            var next = Path.Combine( resolved, part );
            FileSystemInfo info = Directory.Exists( next ) ? new DirectoryInfo( next ) : new FileInfo( next );
            resolved = info.LinkTarget is null ? next : info.ResolveLinkTarget( true )?.FullName
                ?? throw new IOException( ErrorText.Format( ErrorText.CannotResolveTheExportPath, next ) );
        }
        return resolved;
    }

    internal static async Task WriteAsync( string path, Func<Stream, Task> write, Action validate, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var temporary = path + "." + Guid.NewGuid().ToString( "N" ) + ".tmp";
        try
        {
            await using ( var output = new FileStream( temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, WriteBufferBytes, true ) )
            {
                await write( output ).ConfigureAwait( false );
                await output.FlushAsync( ct ).ConfigureAwait( false );
            }
            ct.ThrowIfCancellationRequested();
            validate();
            ct.ThrowIfCancellationRequested();
            File.Move( temporary, path, true );
        }
        finally
        {
            if ( File.Exists( temporary ) )
            {
                File.Delete( temporary );
            }
        }
    }

    /// <summary>Writes UTF-8 text to a destination with the required extension that names none of the protected inputs, checked again before replacing it.</summary>
    internal static async Task WriteTextAsync( string destination, string extension, string text, IEnumerable<string?> protectedPaths,
        string wrongExtension, string sameAsInput, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();
        string Validate( string candidate )
        {
            var path = Path.GetFullPath( candidate );
            if ( !Path.GetExtension( path ).Equals( extension, StringComparison.OrdinalIgnoreCase ) )
            {
                throw new InvalidDataException( wrongExtension );
            }

            ProtectInputs( path, inputs, sameAsInput );
            return path;
        }

        var target = Validate( destination );
        var bytes = System.Text.Encoding.UTF8.GetBytes( text );
        await WriteAsync( target, stream => stream.WriteAsync( bytes, ct ).AsTask(), () => Validate( target ), ct );
    }
}
