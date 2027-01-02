using System.Security.Cryptography;
using System.Text;

namespace Vipl.BookProof.App.Files;

/// <summary>
/// Issue #575, acceptance 3: the pickers of a phone give documents instead of paths, and every file command works with a path. Each document
/// gets a working copy in the folder of the application. A command reads and writes the copy, and what it wrote then goes into the
/// document. The copy stays when the document cannot be written, so no work is lost.
/// </summary>
internal sealed class PickedDocuments( string root )
{
    private const string AccessName = "access";
    private const int AddressCharacters = 32;
    /// <summary>More than the recent projects and files the application remembers, and the documents open in one session.</summary>
    private const int KeptCopies = 32;

    private readonly Dictionary<string, IPickedDocument> _open = new( StringComparer.Ordinal );

    internal static string DefaultRoot { get; } = Path.Combine( UserData.Folder, "BookProof", "Documents" );

    /// <summary>Opens a document by the access that <see cref="IPickedDocument.KeepAccessAsync"/> gave; null when the system refuses.</summary>
    internal Func<string, Task<IPickedDocument?>>? Reopen { get; set; }

    /// <summary>Copies a document that was chosen for reading and returns the path of the copy.</summary>
    internal async Task<string> OpenAsync( IPickedDocument document )
    {
        var path = await PlaceAsync( document );
        await ReadAsync( document, path );
        return path;
    }

    /// <summary>The path at which a command writes for a document that was chosen for saving.</summary>
    internal async Task<string> PlaceAsync( IPickedDocument document )
    {
        // One document keeps one path, so the checks that protect an open source from being overwritten hold for documents too.
        var id = Convert.ToHexStringLower( SHA256.HashData( Encoding.UTF8.GetBytes( document.Address ) ) )[ .. AddressCharacters ];
        var folder = Directory.CreateDirectory( Path.Combine( root, id ) );
        var path = Path.Combine( folder.FullName, SafeName( document.Name ) );
        if ( _open.Remove( path, out var previous ) && !ReferenceEquals( previous, document ) )
        {
            previous.Dispose();
        }

        _open[ path ] = document;
        folder.LastWriteTimeUtc = DateTime.UtcNow;
        await File.WriteAllTextAsync( Path.Combine( folder.FullName, AccessName ), await document.KeepAccessAsync() ?? "" );
        Prune();
        return path;
    }

    /// <summary>
    /// Reads a document again that an earlier session chose, for example from the recent projects. Without the access of the system the copy
    /// opens as it was last read or saved, and <see cref="CanWrite"/> tells that saving needs a new place.
    /// </summary>
    internal async Task RefreshAsync( string path )
    {
        if ( !Owns( path ) || _open.ContainsKey( path ) || Reopen is null )
            return;
        var access = Path.Combine( Path.GetDirectoryName( path )!, AccessName );
        if ( !File.Exists( access ) || await File.ReadAllTextAsync( access ) is not { Length: > 0 } kept )
            return;
        try
        {
            if ( await Reopen( kept ) is not { } document )
                return;
            await ReadAsync( document, path );
            _open[ path ] = document;
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            // Android gives its own types of exception here, which are no IOException. The document was moved or deleted, or its provider is gone. The copy is what is left of it.
        }
    }

    /// <summary>Whether a save to the path reaches its document. An ordinary path always does.</summary>
    internal bool CanWrite( string path ) => !Owns( path ) || _open.ContainsKey( path );

    /// <summary>Waits for a command to write its file and then puts the file into the document it stands for.</summary>
    internal async Task WriteAsync( string path, Task write )
    {
        await write;
        if ( !Owns( path ) )
            return;
        // The provider can fail even while closing the stream. Until then this is the only complete copy.
        var pending = PendingWrite( Path.GetDirectoryName( path ) );
        await File.Create( pending ).DisposeAsync();
        if ( !_open.TryGetValue( path, out var document ) )
        {
            throw new BookOperationRefusedException( UiText.Format( UiText.DocumentAccessLost, Path.GetFileName( path ) ) );
        }

        await CopyToDocumentAsync( path, document );
        File.Delete( pending );
    }

    // Keep the marker outside the folder so a provider cannot choose its name for the document.
    private static string PendingWrite( string? folder ) => folder + ".pending";

    private static async Task CopyToDocumentAsync( string path, IPickedDocument document )
    {
        await using var written = File.OpenRead( path );
        await using var target = await document.OpenWriteAsync();
        await written.CopyToAsync( target );
    }

    private bool Owns( string path ) => path.StartsWith( root + Path.DirectorySeparatorChar, StringComparison.Ordinal );

    /// <summary>Replaces the copy only when the whole document was read.</summary>
    private static async Task ReadAsync( IPickedDocument document, string path )
    {
        if ( File.Exists( PendingWrite( Path.GetDirectoryName( path ) ) ) && File.Exists( path ) )
            return;

        var partial = path + ".part";
        await using ( var copy = File.Create( partial ) )
        {
            await using var source = await document.OpenReadAsync();
            await source.CopyToAsync( copy );
        }

        File.Move( partial, path, overwrite: true );
    }

    /// <summary>A provider may give any text as the name of a document.</summary>
    private static string SafeName( string name )
    {
        var safe = string.Join( '_', name.Split( [ .. Path.GetInvalidFileNameChars(), '/', '\\' ], StringSplitOptions.None ) ).Trim();
        return safe is "" or "." or ".." or AccessName ? "document-" + safe.Trim( '.' ) : safe;
    }

    private void Prune()
    {
        var used = _open.Keys.Select( Path.GetDirectoryName ).ToHashSet( StringComparer.Ordinal );
        var old = new DirectoryInfo( root ).EnumerateDirectories()
            .OrderByDescending( folder => folder.LastWriteTimeUtc )
            .Skip( KeptCopies )
            .Where( folder => !used.Contains( folder.FullName ) && !File.Exists( PendingWrite( folder.FullName ) ) );
        foreach ( var folder in old )
        {
            folder.Delete( true );
        }
    }
}
