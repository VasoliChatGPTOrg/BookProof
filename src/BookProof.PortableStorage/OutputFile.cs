using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.PortableStorage;

/// <summary>Writes a file a feature exports, without ever replacing one of the inputs the workspace protects.</summary>
public static class OutputFile
{
    private const int WriteBufferBytes = 81920;

    public static void ProtectInputs( string path, IEnumerable<string?> inputs, string message )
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

    /// <summary>Links followed while resolving one path, beyond which a chain of links is treated as unresolvable.</summary>
    private const int MaximumLinkDepth = 40;

    /// <summary>
    /// The path with every link resolved, component by component. A link's target is resolved again, because it may itself pass
    /// through linked directories, as /var does to /private/var on macOS.
    /// </summary>
    public static string ResolveLinks( string full ) => ResolveLinks( full, 0 );

    private static string ResolveLinks( string full, int depth )
    {
        var root = Path.GetPathRoot( full )!;
        var resolved = root;
        foreach ( var part in Path.GetRelativePath( root, full ).Split(
            [ Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar ], StringSplitOptions.RemoveEmptyEntries ) )
        {
            var next = Path.Combine( resolved, part );
            FileSystemInfo info = Directory.Exists( next ) ? new DirectoryInfo( next ) : new FileInfo( next );
            if ( info.LinkTarget is null )
            {
                resolved = next;
                continue;
            }

            var target = info.ResolveLinkTarget( true )?.FullName;
            if ( target is null || depth >= MaximumLinkDepth )
            {
                throw new IOException( ErrorText.Format( StorageErrors.CannotResolveTheExportPath, next ) );
            }

            resolved = ResolveLinks( Path.GetFullPath( target ), depth + 1 );
        }
        return resolved;
    }

    public static async Task WriteAsync( string path, Func<Stream, Task> write, Action validate, CancellationToken ct = default )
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

    /// <summary>Atomically replaces a module's own state file using its generated JSON metadata.</summary>
    public static Task WriteJsonAsync<T>( string path, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken ) =>
        WriteAsync( path, output => JsonSerializer.SerializeAsync( output, value, typeInfo, cancellationToken ), () =>
        {
        }, cancellationToken );

    /// <summary>Writes UTF-8 text to a destination with the required extension that names none of the protected inputs, checked again before replacing it.</summary>
    public static Task WriteTextAsync( string destination, string extension, string text, IEnumerable<string?> protectedPaths,
        string wrongExtension, string sameAsInput, CancellationToken ct = default )
        => WriteBytesAsync( destination, extension, Encoding.UTF8.GetBytes( text ), protectedPaths, wrongExtension, sameAsInput, ct );

    /// <summary>
    /// Writes bytes to a destination with the required extension that names none of the protected inputs, checked again
    /// before replacing it. The destination keeps its earlier content unless the whole file was written.
    /// </summary>
    public static async Task WriteBytesAsync( string destination, string extension, ReadOnlyMemory<byte> bytes, IEnumerable<string?> protectedPaths,
        string wrongExtension, string sameAsInput, CancellationToken ct = default )
    {
        var inputs = protectedPaths.ToArray();

        var target = Validate( destination );
        await WriteAsync( target, stream => stream.WriteAsync( bytes, ct ).AsTask(), () => Validate( target ), ct );
        return;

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
    }
}
