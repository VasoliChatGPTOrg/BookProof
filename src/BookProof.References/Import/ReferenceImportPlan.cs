namespace Vipl.BookProof.References;

public enum ReferenceImportScope
{
    Project, Local
}

/// <summary>
/// Previews a single file against the project and device snapshots. Only the chosen destination can change, and
/// its owner checks that the snapshot is still current before committing the imported items (#386, #659).
/// </summary>
public sealed class ReferenceImportPlan
{
    // Replacing the revision can preserve both the session and an unanchored library.
    private sealed record ProjectDestination( EditingSession Session, Book Revision, CitationLibrary Library )
    {
        internal bool IsCurrent => ReferenceEquals( Revision, Session.Project.After );
    }

    private readonly ProjectDestination? _project;
    private readonly LocalReferenceLibrary _device;
    private readonly CitationLibrary _local;

    private ReferenceImportPlan( ProjectDestination? project, LocalReferenceLibrary device, CitationLibrary local, ReferenceImport import, CancellationToken ct )
    {
        _project = project;
        _device = device;
        _local = local;
        Local = import.Preview( local, ct );
        Project = project is null ? null : import.Preview( project.Library, ct );
    }

    public ReferenceImportPreview Local { get; }

    public ReferenceImportPreview? Project { get; }

    public static async Task<ReferenceImportPlan> PrepareAsync( EditingSession session, LocalReferenceLibrary device, string path, ReadOnlyMemory<byte> bytes, CancellationToken ct )
    {
        ProjectDestination? project = session.Project.After is { } revision ? new( session, revision, session.Project.Citations ) : null;
        var local = await device.ReadAsync( ct );
        return await Task.Run( () =>
        {
            var import = ReferenceImport.Parse( path, ReferenceImport.FileIdentity( path ), bytes, ct );
            return new ReferenceImportPlan( project, device, local, import, ct );
        },
            ct );
    }

    /// <summary>The number imported. A dismissed dialog, an unavailable destination or an empty preview writes nothing.</summary>
    public async Task<int> ApplyAsync( ReferenceImportScope? selected, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        switch ( selected )
        {
            case ReferenceImportScope.Project when _project is { IsCurrent: true } && Project is { CanImport: true }:
                _project.Session.ChangeCitations( _project.Library, Project.Apply( _project.Library ) );
                return Project.Added.Length;
            case ReferenceImportScope.Local when Local.CanImport:
                if ( !await _device.TryReplaceAsync( _local, Local.Apply( _local ), ct ) )
                {
                    throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryChanged );
                }

                return Local.Added.Length;
            default:
                return 0;
        }
    }
}
