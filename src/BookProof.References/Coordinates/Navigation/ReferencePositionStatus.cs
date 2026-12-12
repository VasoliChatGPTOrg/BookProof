using System.Runtime.CompilerServices;

namespace Vipl.BookProof.References;

/// <summary>Canonical labels at a revision offset (#608). Closed sessions do not keep their books alive in the status bar.</summary>
public sealed class ReferencePositionStatus
{
    private sealed record Snapshot( Book Book, ReferenceSystemLibrary Library, long Version, ImmutableArray<ReferenceMap> Maps )
    {
        internal bool Matches( EditingSession session ) => Version == session.ChangeVersion && ReferenceEquals( Book, session.Project.After ) &&
            ReferenceEquals( Library, session.Project.References );
    }

    private readonly ConditionalWeakTable<EditingSession, Snapshot> _snapshots = new();

    public async Task<ImmutableArray<string>> LabelsAsync( EditingSession session, string path, int offset, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( session.Project.After is not { } book || session.Project.References is not { Schemes.IsEmpty: false } library ||
            HasDraft() || ReferenceMap.PlaceOf( book, path, offset ) is not { } place )
            return [];

        if ( _snapshots.TryGetValue( session, out var cached ) && cached.Matches( session ) )
            return ReferenceLocatorWorkbench.LabelsAt( cached.Maps, place );

        var version = session.ChangeVersion;
        var maps = await Task.Run( () => new ReferenceMap.Builder( book, BookSide.Revision, library, ct ).All(), ct );
        ct.ThrowIfCancellationRequested();
        Snapshot snapshot = new( book, library, version, maps );
        if ( !snapshot.Matches( session ) || HasDraft() )
            return [];

        _snapshots.AddOrUpdate( session, snapshot );
        return ReferenceLocatorWorkbench.LabelsAt( maps, place );

        bool HasDraft() => session.FindBuffer( BookSide.Revision, path ) is { Modified: true } or { Error: not null };
    }
}
