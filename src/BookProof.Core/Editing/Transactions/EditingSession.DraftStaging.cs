namespace Vipl.BookProof.Core;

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
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var profile = Project.Profile;
        var drafts = CaptureRevisionDrafts( revision );
        if ( drafts.IsEmpty )
            return Task.FromResult( revision );
        var snapshot = BookSnapshot.Capture( revision, ct );
        return Task.Run( () => StageRevisionDraftsAsync( snapshot, drafts, profile, ct ), ct );
    }

    /// <summary>
    /// The revision with the given text sources replaced, staged on a copy without the edit-conformance policy, which
    /// governs what may be saved, not what may be read; the committed book when there is nothing to replace. Nothing
    /// is committed.
    /// </summary>
    public Task<Book> StageRevisionSourcesAsync( IReadOnlyList<( string Path, string Source )> sources, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var revision = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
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
