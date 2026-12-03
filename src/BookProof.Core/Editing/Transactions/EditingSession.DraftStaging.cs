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
