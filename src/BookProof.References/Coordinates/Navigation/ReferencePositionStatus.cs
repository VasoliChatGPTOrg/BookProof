using System.Runtime.CompilerServices;

namespace Vipl.BookProof.References;

/// <summary>
/// Canonical labels at a revision offset (#608) and the labels standing in a revision document (#686 "inline Design/Code markers"),
/// read from one set of reference maps per state of the book and its references. The maps of a state are built once, off the UI
/// thread, however many views ask while they are built (#686 "background large-book mapping"): the status bar, the Code view and the
/// Design view of a large book share the one build, and a reader who moves on before it ends does not start it over. Closed sessions
/// do not keep their books alive here.
/// </summary>
public sealed class ReferencePositionStatus
{
    private sealed record Snapshot( Book Book, ReferenceSystemLibrary Library, ImmutableArray<ReferenceMap> Maps )
    {
        private readonly Dictionary<string, ImmutableArray<ReferenceInlineMarker>> _markers = new( StringComparer.Ordinal );

        /// <summary>
        /// The maps describe the session's committed revision and references, both replaced rather than changed in place. A draft typed
        /// in one document therefore does not discard the labels of the others.
        /// </summary>
        internal bool Matches( EditingSession session ) => ReferenceEquals( Book, session.Project.After ) && ReferenceEquals( Library, session.Project.References );

        /// <summary>The markers of a document, collected once per snapshot; read on the UI thread only.</summary>
        internal ImmutableArray<ReferenceInlineMarker> Markers( string path )
        {
            if ( !_markers.TryGetValue( path, out var markers ) )
            {
                _markers[ path ] = markers = ReferenceInlineMarker.In( Maps, path );
            }

            return markers;
        }
    }

    /// <summary>
    /// The maps of one state being built for everyone who asks meanwhile. It belongs to no caller, so a caller who stops waiting does
    /// not end it; it is abandoned when the session's book or references are replaced before it ends.
    /// </summary>
    private sealed record MapBuild( Book Book, ReferenceSystemLibrary Library, CancellationTokenSource Abandoned, Task<ImmutableArray<ReferenceMap>> Maps )
    {
        internal bool Serves( Book book, ReferenceSystemLibrary library ) =>
            ReferenceEquals( Book, book ) && ReferenceEquals( Library, library ) && Maps is { IsFaulted: false, IsCanceled: false };
    }

    private readonly ConditionalWeakTable<EditingSession, Snapshot> _snapshots = new();
    private readonly ConditionalWeakTable<EditingSession, MapBuild> _builds = new();
    private readonly Lock _buildsGate = new();
    private int _mapBuilds;

    /// <summary>How many times the maps of a book were built; states the work done for a large book without measuring time.</summary>
    public int MapBuilds => Volatile.Read( ref _mapBuilds );

    public async Task<ImmutableArray<string>> LabelsAsync( EditingSession session, string path, int offset, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( session.Project.After is not { } book || HasDraft( session, path ) || ReferenceMap.PlaceOf( book, path, offset ) is not { } place )
            return [];

        return await SnapshotAsync( session, ct ) is { } snapshot && !HasDraft( session, path ) ? ReferenceLocatorWorkbench.LabelsAt( snapshot.Maps, place ) : [];
    }

    /// <summary>
    /// The canonical labels standing in a revision document, in source order, after building the maps off the UI thread when the book
    /// or its references changed. Empty for a document with a pending or invalid draft, whose offsets are not the committed text.
    /// </summary>
    public async Task<ImmutableArray<ReferenceInlineMarker>> MarkersAsync( EditingSession session, string path, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        return !HasDraft( session, path ) && await SnapshotAsync( session, ct ) is { } snapshot && !HasDraft( session, path ) ? snapshot.Markers( path ) : [];
    }

    /// <summary>
    /// The markers of a document for drawing, which cannot wait. False when the maps of the session's present book and references are
    /// not built yet: the caller asks <see cref="PrepareAsync"/> and draws again when it completes. True with no markers when there
    /// is nothing to place or the document has a pending or invalid draft, so labels of another text are never drawn.
    /// </summary>
    public bool TryPreparedMarkers( EditingSession session, string path, out ImmutableArray<ReferenceInlineMarker> markers )
    {
        markers = [];
        if ( !Placeable( session ) || HasDraft( session, path ) )
            return true;
        if ( !_snapshots.TryGetValue( session, out var cached ) || !cached.Matches( session ) )
            return false;

        markers = cached.Markers( path );
        return true;
    }

    /// <summary>Builds the maps of the session's present book and references off the UI thread; false when it changed meanwhile.</summary>
    public async Task<bool> PrepareAsync( EditingSession session, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        return !Placeable( session ) || await SnapshotAsync( session, ct ) is not null;
    }

    private static bool Placeable( EditingSession session ) => session.Project is { After: not null, References.Schemes.IsEmpty: false };

    /// <summary>
    /// The maps of the committed revision, kept until the book or its references change. Null when there is nothing to place or the
    /// session changed while the maps were built.
    /// </summary>
    private async Task<Snapshot?> SnapshotAsync( EditingSession session, CancellationToken ct )
    {
        if ( session.Project.After is not { } book || session.Project.References is not { Schemes.IsEmpty: false } library )
            return null;
        if ( Current( session ) is { } cached )
            return cached;

        ImmutableArray<ReferenceMap> maps;
        try
        {
            maps = await Build( session, book, library ).WaitAsync( ct );
        }
        catch ( OperationCanceledException ) when ( !ct.IsCancellationRequested )
        {
            // The build was abandoned for a newer book or newer references; this caller did not stop waiting.
            return null;
        }

        if ( Current( session ) is { } stored )
            return stored;

        Snapshot snapshot = new( book, library, maps );
        if ( !snapshot.Matches( session ) )
            return null;

        _snapshots.AddOrUpdate( session, snapshot );
        return snapshot;
    }

    private Snapshot? Current( EditingSession session ) => _snapshots.TryGetValue( session, out var cached ) && cached.Matches( session ) ? cached : null;

    /// <summary>The running or finished build of a state, or a new one that abandons the build of the session's earlier state.</summary>
    private Task<ImmutableArray<ReferenceMap>> Build( EditingSession session, Book book, ReferenceSystemLibrary library )
    {
        lock ( _buildsGate )
        {
            if ( _builds.TryGetValue( session, out var running ) )
            {
                if ( running.Serves( book, library ) )
                    return running.Maps;

                running.Abandoned.Cancel();
            }

            CancellationTokenSource abandoned = new();
            var ended = abandoned.Token;
            Interlocked.Increment( ref _mapBuilds );
            MapBuild build = new( book, library, abandoned, Task.Run( () => new ReferenceMap.Builder( book, BookSide.Revision, library, ended ).All(), ended ) );
            _builds.AddOrUpdate( session, build );
            return build.Maps;
        }
    }

    private static bool HasDraft( EditingSession session, string path ) => session.FindBuffer( BookSide.Revision, path ) is { Modified: true } or { Error: not null };
}
