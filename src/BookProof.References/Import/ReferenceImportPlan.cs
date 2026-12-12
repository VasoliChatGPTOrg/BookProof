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
    private readonly EditingSession _session;
    private readonly CitationLibrary? _project;
    private readonly LocalReferenceLibrary _device;
    private readonly CitationLibrary _local;

    private ReferenceImportPlan( EditingSession session, CitationLibrary? project, LocalReferenceLibrary device, CitationLibrary local, ReferenceImport import, CancellationToken ct )
    {
        _session = session;
        _project = project;
        _device = device;
        _local = local;
        Local = import.Preview( local, ct );
        Project = project is null ? null : import.Preview( project, ct );
    }

    public ReferenceImportPreview Local { get; }

    public ReferenceImportPreview? Project { get; }

    public static async Task<ReferenceImportPlan> PrepareAsync( EditingSession session, LocalReferenceLibrary device, string path, ReadOnlyMemory<byte> bytes, CancellationToken ct )
    {
        var project = session.Project.After is null ? null : session.Project.Citations;
        var local = await device.ReadAsync( ct );
        return await Task.Run( () =>
        {
            var import = ReferenceImport.Parse( path, ReferenceImport.FileIdentity( path ), bytes, ct );
            return new ReferenceImportPlan( session, project, device, local, import, ct );
        },
            ct );
    }

    /// <summary>The number imported. A dismissed dialog, an unavailable destination or an empty preview writes nothing.</summary>
    public async Task<int> ApplyAsync( ReferenceImportScope? selected, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        switch ( selected )
        {
            case ReferenceImportScope.Project when _project is not null && Project is { CanImport: true }:
                _session.ChangeCitations( _project, Project.Apply( _project ) );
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
