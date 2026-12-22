namespace Vipl.BookProof.References;

/// <summary>Only a committed import supplies a destination and count for the current window.</summary>
internal readonly record struct ReferenceImportResult( ReferenceImportScope Destination, int Count );

/// <summary>Keep file selection, parsing and preview in the book that requested the import.</summary>
internal sealed class ReferenceImportWorkflow( Func<EditingSession?> currentSession, LocalReferenceLibrary device )
{
    public async Task<ReferenceImportResult?> RunAsync( Func<ImmutableArray<string>, Task<string?>> pick,
        Func<string, CancellationToken, Task<ImmutableArray<byte>>> read,
        Func<string, ReferenceImportPlan, Task<ReferenceImportScope?>> preview,
        CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( currentSession() is not { } session )
            return null;
        var revision = session.Project.After;
        if ( await pick( ReferenceImport.FilePatterns ) is not { } path || !SameBook() )
            return null;

        ReferenceImportPlan plan;
        try
        {
            var bytes = await read( path, ct );
            if ( !SameBook() )
                return null;
            plan = await ReferenceImportPlan.PrepareAsync( session, device, path, bytes.AsMemory(), ct );
        }
        catch ( Exception error ) when ( error is InvalidDataException or IOException or UnauthorizedAccessException && !SameBook() )
        {
            return null;
        }

        if ( !SameBook() )
            return null;
        if ( await preview( Path.GetFileName( path ), plan ) is not { } selected || !SameView() )
            return null;

        // A device choice is independent of the revision. The plan validates its selected destination at commit.
        var count = await plan.ApplyAsync( selected, ct );
        return count > 0 && SameBook() ? new( selected, count ) : null;

        bool SameView() => !ct.IsCancellationRequested && ReferenceEquals( currentSession(), session );

        bool SameBook() => SameView() && ReferenceEquals( revision, session.Project.After );
    }
}
