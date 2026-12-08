using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Core;

/// <summary>One recovery version: when it was written, which project it belongs to and how many drafts it holds.</summary>
public sealed record RecoveryVersion( string Directory, DateTimeOffset Created, string? ProjectPath, string? RevisionName, int Drafts, int InvalidDrafts );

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

    // Written last, so a version without it was interrupted and is never offered.
    private const string VersionFile = "version.json";
    private const string VersionNameFormat = "yyyyMMdd'T'HHmmssfffffff'Z'";

    private readonly FileStream _lock;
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
        var project = session.Project.SaveAsync( Path.Combine( version.Directory, ProjectFile ), cancellationToken );
        await project.ConfigureAwait( false );
        await WriteJsonAsync( Path.Combine( version.Directory, DraftsFile ), drafts, RecoveryJson.Default.RecoveredDraftArray, cancellationToken ).ConfigureAwait( false );
        await WriteJsonAsync( Path.Combine( version.Directory, VersionFile ), version with
        {
            Directory = ""
        }, RecoveryJson.Default.RecoveryVersion, cancellationToken ).ConfigureAwait( false );
        RemoveOlderVersions( version.Directory );
        return version;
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
        var project = await ReviewProject.LoadAsync( ProjectArchive( version ), cancellationToken ).ConfigureAwait( false );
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
                   ?? throw new InvalidDataException( ErrorText.TheRecoveryVersionIsDamaged );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.TheRecoveryVersionIsDamaged, error );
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
    }

    /// <summary>Removes the folders of abandoned workspaces whose versions were restored or discarded.</summary>
    public static void Discard( IEnumerable<RecoveryVersion> versions )
    {
        foreach ( var directory in versions.Select( version => Path.GetDirectoryName( version.Directory )! ).Distinct() )
        {
            if ( System.IO.Directory.Exists( directory ) && IsAbandoned( directory ) )
            {
                System.IO.Directory.Delete( directory, true );
            }
        }
    }

    /// <summary>Stops recording without removing the versions, as a process that ends unexpectedly leaves them.</summary>
    public void Abandon()
    {
        _disposed = true;
        _lock.Dispose();
    }

    /// <summary>Closes the workspace normally: its versions are no longer needed.</summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        Abandon();
        System.IO.Directory.Delete( Directory, true );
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

    private static Task WriteJsonAsync<T>( string path, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken ) =>
        OutputFile.WriteAsync( path, output => JsonSerializer.SerializeAsync( output, value, typeInfo, cancellationToken ), () =>
        {
        }, cancellationToken );

    /// <summary>The drafts and version files, written with default options.</summary>
    [ JsonSerializable( typeof( RecoveredDraft[] ) ) ]
    [ JsonSerializable( typeof( RecoveryVersion ) ) ]
    private sealed partial class RecoveryJson : JsonSerializerContext;
}
