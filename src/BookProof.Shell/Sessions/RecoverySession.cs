using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell;

/// <summary>One recovery version: when it was written, which project it belongs to and how many drafts it holds.</summary>
public sealed record RecoveryVersion( string Directory, DateTimeOffset Created, string? ProjectPath, string? RevisionName, int Drafts, int InvalidDrafts )
{
    /// <summary>The file beside the versions that holds the scan, which they share. Null without a scan and in a version whose project holds it.</summary>
    public string? Scan { get; init; }

    [ JsonIgnore ]
    public string? ScanPath => Scan is null ? null : Path.Combine( Path.GetDirectoryName( Directory )!, Scan );
}

/// <summary>A source draft as it was when a recovery version was written, whether or not it was valid.</summary>
public sealed record RecoveredDraft( BookSide Side, string Path, string Source );

/// <summary>A recovery version read back: its committed project, its drafts and the user's project path, which it never wrote.</summary>
public sealed record RecoveredWorkspace( ReviewProject Project, IReadOnlyList<RecoveredDraft> Drafts, string? ProjectPath );

/// <summary>
/// Crash recovery for one running workspace. Each version is a project archive of the committed books with every
/// modified draft beside it, written under the recovery root and never at the user's project path, so writing one
/// never saves the project or changes its saved state. The running workspace holds its folder's lock; a folder whose
/// lock is free was left by a process that ended without closing its workspace, and its versions are offered at the
/// next start. Closing the workspace normally removes its folder.
/// </summary>
public sealed partial class RecoverySession : IDisposable
{
    /// <summary>How many complete versions a workspace keeps; older ones are removed after each new version.</summary>
    public const int RetainedVersions = 5;

    private const string LockFile = "session.lock";
    private const string ProjectFile = "project.bookproof";
    private const string DraftsFile = "drafts.json";
    private const string ScanExtension = ".pdf";

    // Written last, so a version without it was interrupted and is never offered.
    private const string VersionFile = "version.json";
    private const string VersionNameFormat = "yyyyMMdd'T'HHmmssfffffff'Z'";

    private readonly FileStream _lock;
    private readonly CancellationTokenSource _closing = new();
    private Task _writing = Task.CompletedTask;

    // By far the largest part of a project. It does not change while the reader edits, so one copy serves every version (#63).
    private ( ImmutableArray<byte> Content, string File ) _scan;
    private bool _disposed;

    private RecoverySession( string directory, FileStream lockStream )
    {
        Directory = directory;
        _lock = lockStream;
    }

    /// <summary>The folder that holds this workspace's versions.</summary>
    public string Directory { get; }

    /// <summary>Starts recording versions for a new workspace in its own locked folder under <paramref name="root"/>.</summary>
    public static RecoverySession Start( string root )
    {
        var directory = Path.Combine( root, Guid.NewGuid().ToString( "N" ) );
        System.IO.Directory.CreateDirectory( directory );
        return new( directory, new FileStream( Path.Combine( directory, LockFile ), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None ) );
    }

    /// <summary>
    /// Writes a new version of the session's committed project and modified drafts, then removes versions beyond
    /// <see cref="RetainedVersions"/>. The project and drafts are captured before the first write begins.
    /// </summary>
    public async Task<RecoveryVersion> SaveAsync( EditingSession session, string? projectPath, CancellationToken cancellationToken = default )
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        using var work = CancellationTokenSource.CreateLinkedTokenSource( _closing.Token, cancellationToken );
        var token = work.Token;
        var created = DateTimeOffset.UtcNow;
        var modified = session.Buffers.Where( buffer => buffer.Modified ).ToArray();
        RecoveredDraft[] drafts = [ .. modified.Select( buffer => new RecoveredDraft( buffer.Side, buffer.Path, buffer.Draft ) ) ];
        var version = new RecoveryVersion( Path.Combine( Directory, created.ToString( VersionNameFormat, CultureInfo.InvariantCulture ) ),
            created,
            projectPath,
            session.Project.After?.Name,
            drafts.Length,
            modified.Count( buffer => buffer.Error is not null ) );
        System.IO.Directory.CreateDirectory( version.Directory );
        var scan = session.Project.PdfContent;
        var project = session.Project.SaveWithoutScanAsync( ProjectArchive( version ), token );

        // Closing waits for the writer, so no part of it may need the thread that closes.
        var writing = Task.Run( WriteAsync, CancellationToken.None );
        _writing = writing;
        return await writing.ConfigureAwait( false );

        async Task<RecoveryVersion> WriteAsync()
        {
            await project.ConfigureAwait( false );
            var written = version with
            {
                Scan = await KeepScanAsync( scan, version, token ).ConfigureAwait( false )
            };
            await OutputFile.WriteJsonAsync( Path.Combine( version.Directory, DraftsFile ), drafts, RecoveryJson.Default.RecoveredDraftArray, token ).ConfigureAwait( false );
            await OutputFile.WriteJsonAsync( Path.Combine( version.Directory, VersionFile ), written with
            {
                Directory = ""
            }, RecoveryJson.Default.RecoveryVersion, token ).ConfigureAwait( false );
            RemoveOlderVersions( version.Directory );
            return written;
        }
    }

    /// <summary>The complete versions of every workspace that ended without closing, newest first; running workspaces are skipped.</summary>
    public static IReadOnlyList<RecoveryVersion> FindAbandoned( string root )
    {
        if ( !System.IO.Directory.Exists( root ) )
            return [];
        return System.IO.Directory.EnumerateDirectories( root )
            .Where( IsAbandoned )
            .SelectMany( CompleteVersions )
            .OrderByDescending( version => version.Created )
            .ToArray();
    }

    /// <summary>Reads a version's committed project and drafts.</summary>
    public static async Task<RecoveredWorkspace> LoadAsync( RecoveryVersion version, CancellationToken cancellationToken = default )
    {
        var project = await ReviewProject.LoadAsync( ProjectArchive( version ), version.ScanPath, cancellationToken ).ConfigureAwait( false );
        return new( project, await LoadDraftsAsync( version, cancellationToken ).ConfigureAwait( false ), version.ProjectPath );
    }

    /// <summary>The project archive of a version, which opens like any project but is never the user's project file.</summary>
    public static string ProjectArchive( RecoveryVersion version ) => Path.Combine( version.Directory, ProjectFile );

    /// <summary>Reads the drafts a version recorded beside its committed project.</summary>
    public static async Task<IReadOnlyList<RecoveredDraft>> LoadDraftsAsync( RecoveryVersion version, CancellationToken cancellationToken = default )
    {
        try
        {
            await using var drafts = File.OpenRead( Path.Combine( version.Directory, DraftsFile ) );
            return await JsonSerializer.DeserializeAsync( drafts, RecoveryJson.Default.RecoveredDraftArray, cancellationToken ).ConfigureAwait( false )
                   ?? throw new InvalidDataException( ShellText.TheRecoveryVersionIsDamaged );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ShellText.TheRecoveryVersionIsDamaged, error );
        }
    }

    /// <summary>Removes this workspace's versions once the user saved its work; later edits record new ones.</summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf( _disposed, this );
        foreach ( var version in System.IO.Directory.EnumerateDirectories( Directory ).ToArray() )
        {
            System.IO.Directory.Delete( version, true );
        }

        RemoveUnusedScans();
        _scan = default;
    }

    /// <summary>Removes the folders of abandoned workspaces whose versions were restored or discarded.</summary>
    public static void Discard( IEnumerable<RecoveryVersion> versions )
    {
        foreach ( var directory in versions.Select( version => Path.GetDirectoryName( version.Directory )! ).Distinct() )
        {
            if ( System.IO.Directory.Exists( directory ) && IsAbandoned( directory ) )
            {
                RemoveFolder( directory );
            }
        }
    }

    /// <summary>
    /// Removes the folders of abandoned workspaces that hold no version. Nothing in them can be restored, and what the interrupted write left can
    /// be as large as a scan. A folder without a lock file may belong to a workspace that is just starting.
    /// </summary>
    public static void RemoveUnfinished( string root )
    {
        if ( !System.IO.Directory.Exists( root ) )
            return;
        foreach ( var directory in System.IO.Directory.EnumerateDirectories( root ).Where( IsUnfinished ).ToArray() )
        {
            RemoveFolder( directory );
        }
    }

    private static void RemoveFolder( string directory )
    {
        try
        {
            System.IO.Directory.Delete( directory, true );
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException )
        {
            // Another program removes it at the same time, or still reads it. The next start tries again.
        }
    }

    private static bool IsUnfinished( string directory ) => File.Exists( Path.Combine( directory, LockFile ) ) && IsAbandoned( directory )
        && !System.IO.Directory.EnumerateDirectories( directory ).Any( version => File.Exists( Path.Combine( version, VersionFile ) ) );

    /// <summary>Stops recording without removing the versions, as a process that ends unexpectedly leaves them. A version being written ends first.</summary>
    public void Abandon()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _closing.Cancel();
        ( ( IAsyncResult ) _writing ).AsyncWaitHandle.WaitOne();
        _closing.Dispose();
        _lock.Dispose();
    }

    /// <summary>Closes the workspace normally: its versions are no longer needed.</summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        Abandon();
        RemoveFolder( Directory );
    }

    /// <summary>Removes complete versions beyond the retention limit and versions whose writing was interrupted.</summary>
    private void RemoveOlderVersions( string current )
    {
        var complete = CompleteVersions( Directory ).OrderByDescending( version => version.Created ).ToArray();
        var interrupted = System.IO.Directory.EnumerateDirectories( Directory )
            .Where( candidate => candidate != current && complete.All( version => version.Directory != candidate ) );
        foreach ( var stale in complete.Skip( RetainedVersions ).Select( version => version.Directory ).Concat( interrupted ).ToArray() )
        {
            System.IO.Directory.Delete( stale, true );
        }

        RemoveUnusedScans();
    }

    /// <summary>Writes the scan unless the version before it already did, and returns the name of its file.</summary>
    private async Task<string?> KeepScanAsync( ImmutableArray<byte> scan, RecoveryVersion version, CancellationToken cancellationToken )
    {
        if ( scan.IsDefault )
            return null;
        if ( scan == _scan.Content )
            return _scan.File;
        var file = Path.GetFileName( version.Directory ) + ScanExtension;
        await OutputFile.WriteAsync( Path.Combine( Directory, file ), output => output.WriteAsync( scan.AsMemory(), cancellationToken ).AsTask(), () =>
        {
        }, cancellationToken ).ConfigureAwait( false );
        _scan = ( scan, file );
        return file;
    }

    private void RemoveUnusedScans()
    {
        var used = CompleteVersions( Directory ).Select( version => version.Scan ).ToHashSet();
        foreach ( var scan in System.IO.Directory.EnumerateFiles( Directory, "*" + ScanExtension ).Where( scan => !used.Contains( Path.GetFileName( scan ) ) ).ToArray() )
        {
            File.Delete( scan );
        }
    }

    private static bool IsAbandoned( string directory )
    {
        try
        {
            using var probe = new FileStream( Path.Combine( directory, LockFile ), FileMode.Open, FileAccess.ReadWrite, FileShare.None );
            return true;
        }
        catch ( FileNotFoundException )
        {
            return true;
        }
        catch ( IOException )
        {
            return false;
        }
    }

    private static IEnumerable<RecoveryVersion> CompleteVersions( string directory )
    {
        foreach ( var candidate in System.IO.Directory.EnumerateDirectories( directory ) )
        {
            var path = Path.Combine( candidate, VersionFile );
            if ( !File.Exists( path ) )
                continue;
            RecoveryVersion? version;
            try
            {
                version = JsonSerializer.Deserialize( File.ReadAllText( path ), RecoveryJson.Default.RecoveryVersion );
            }
            catch ( JsonException )
            {
                continue;
            }

            if ( version is not null )
            {
                yield return version with
                {
                    Directory = candidate
                };
            }
        }
    }

    /// <summary>The drafts and version files, written with default options.</summary>
    [ JsonSerializable( typeof( RecoveredDraft[] ) ) ]
    [ JsonSerializable( typeof( RecoveryVersion ) ) ]
    private sealed partial class RecoveryJson : JsonSerializerContext;
}
