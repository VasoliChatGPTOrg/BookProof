using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>Transactions and dry runs use the same source-conflict and profile policy.</summary>
    private ImmutableArray<TextResourceEdit> CaptureRevisionDrafts( Book book )
    {
        if ( DraftPolicy.RevisionChangeBlocked( Buffers ) is { } blocked )
        {
            throw new BookOperationRefusedException( blocked );
        }
        var edits = ImmutableArray.CreateBuilder<TextResourceEdit>();
        foreach ( var buffer in Buffers.Where( buffer => buffer.Modified ) )
        {
            if ( book.GetResourceSource( buffer.Path ) != buffer.Baseline )
            {
                throw new BookOperationRefusedException( DraftPolicy.Conflict( buffer.Path ) );
            }
            edits.Add( new( buffer.Path, buffer.Draft ) );
        }
        return edits.ToImmutable();
    }

    /// <summary>
    /// The revision as a transaction would stage it now: the committed book when no draft is pending, otherwise a copy
    /// with the valid drafts applied under the edit-conformance policy. Nothing is committed; a feature uses it to
    /// inspect what its edit would meet.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No revision is open, or a draft is invalid or conflicts with its source.</exception>
    public Task<Book> StageRevisionAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        var profile = Project.Profile;
        var drafts = CaptureRevisionDrafts( revision );
        if ( drafts.IsEmpty )
            return Task.FromResult( revision );
        var snapshot = BookSnapshot.Capture( revision, ct );
        return Task.Run( () => StageRevisionDraftsAsync( snapshot, drafts, profile, ct ), ct );
    }

    /// <summary>
    /// Runs a dry run over a private copy of the Revision as it stands with its valid drafts, off the caller's context. The
    /// Revision, its drafts and the history are left as they were; a feature outside Core previews its edit with it.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, or a draft is invalid or conflicts with its source.</exception>
    public Task<TPreview> PreviewRevisionAsync<TPreview>( Func<Book, TPreview> run, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( run );
        return PreviewRevisionAsync( ( book, _ ) => Task.FromResult( run( book ) ), ct );
    }

    /// <summary>Runs asynchronous analysis on a private revision with all valid pending drafts.</summary>
    public async Task<TPreview> PreviewRevisionAsync<TPreview>( Func<Book, CancellationToken, Task<TPreview>> run, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( run );
        var book = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        var drafts = CaptureRevisionDrafts( book );
        var snapshot = BookSnapshot.Capture( book, ct );
        var profile = Project.Profile;
        var preview = await Task.Run( async () => await run( await StageRevisionDraftsAsync( snapshot, drafts, profile, ct ).ConfigureAwait( false ), ct ).ConfigureAwait( false ), ct );
        ct.ThrowIfCancellationRequested();
        return preview;
    }

    /// <summary>
    /// The revision with the given text sources replaced, staged on a copy without the edit-conformance policy, which
    /// governs what may be saved, not what may be read; the committed book when there is nothing to replace. Nothing
    /// is committed.
    /// </summary>
    public Task<Book> StageRevisionSourcesAsync( IReadOnlyList<( string Path, string Source )> sources, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        if ( sources.Count == 0 )
            return Task.FromResult( revision );
        var snapshot = BookSnapshot.Capture( revision, ct );
        return Task.Run( async () =>
        {
            var copy = await snapshot.RestoreAsync( ct ).ConfigureAwait( false );
            return await copy.ApplyTextSourcesAsync( sources.Select( source => new TextResourceEdit( source.Path, source.Source ) ), ct ).ConfigureAwait( false );
        },
            ct );
    }

    /// <summary>
    /// The revision as it reads with its drafts, for a view of what the book holds (#463). An invalid draft leaves the text that was valid before
    /// it. The result shares what no draft changes with the revision, so it is only read and never edited.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No revision is open.</exception>
    /// <exception cref="InvalidDataException">A draft of the package names no readable document.</exception>
    public Task<Book> ReadRevisionAsync( CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionEPUBFirst );
        var drafts = Buffers.Where( buffer => buffer is { Side: BookSide.Revision, Modified: true } )
            .ToImmutableDictionary( buffer => buffer.Path, buffer => buffer.ValidPreview, StringComparer.Ordinal );
        return drafts.IsEmpty ? Task.FromResult( revision ) : Task.Run( () => revision.ReadWithAsync( drafts, ct ), ct );
    }

    /// <summary>Whether a text of the revision still is <paramref name="source"/>, in a draft without an error or as applied, so a place in it stands where it was read.</summary>
    public bool StillHolds( string path, string source ) => FindBuffer( BookSide.Revision, path ) is { } buffer
        ? buffer.Error is null && buffer.Draft == source
        : Project.After is { } revision && revision.FindResource( path ) is { IsText: true } && revision.GetResourceSource( path ) == source;

    private static async Task<Book> StageRevisionDraftsAsync( BookSnapshot snapshot, ImmutableArray<TextResourceEdit> edits,
        ValidationProfile profile, CancellationToken ct )
    {
        var staged = await snapshot.RestoreAsync( ct ).ConfigureAwait( false );
        if ( edits.IsEmpty )
            return staged;
        var existing = EditConformance.Findings( staged, profile, ct );
        staged = await staged.ApplyTextSourcesAsync( edits, ct ).ConfigureAwait( false );
        EditConformance.ThrowIfIntroduced( existing, staged, profile, ct );
        return staged;
    }
}
