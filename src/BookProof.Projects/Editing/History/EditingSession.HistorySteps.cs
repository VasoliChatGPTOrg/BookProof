using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>Code, Design, context menus and global commands all use this same history scope decision.</summary>
    public HistoryStep DescribeHistory( SourceBuffer? active, bool redo )
    {
        if ( active is not null && !Buffers.Contains( active ) )
        {
            throw new InvalidOperationException( ProjectsErrors.BufferBelongsToAnotherSession );
        }
        if ( active is not null && ( redo ? active.CanRedo : active.CanUndo ) )
            return new( HistoryScope.Draft, active.Path );
        var available = redo ? CanRedo : CanUndo;
        if ( HasDrafts && ( !available || !PreservesDrafts( _history.Peek( redo ) ) ) )
            return new( HistoryScope.PendingDrafts );
        return new( available ? HistoryScope.Revision : HistoryScope.None );
    }

    public HistoryOverview CaptureHistory( SourceBuffer? active ) => new( DescribeHistory( active, false ),
        DescribeHistory( active, true ),
        _history.UndoCount,
        _history.RedoCount,
        HistoryBytes,
        TrimmedHistoryCount,
        [ .. Buffers
            .Where( buffer => !buffer.ReadOnly )
            .Select( buffer => buffer.CaptureEditState() ) ] );

    /// <summary>Steps the active source's shared draft history, or one committed Revision transaction when all drafts are resolved.</summary>
    public async Task<HistoryStep> StepHistoryAsync( SourceBuffer? active, bool redo, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var step = DescribeHistory( active, redo );
        switch ( step.Scope )
        {
            case HistoryScope.PendingDrafts:
                throw new BookOperationRefusedException( DraftPolicy.HistoryBlocked( Buffers )! );

            case HistoryScope.Draft when active is not null:
                RestoreDraft( active, redo );
                break;

            case HistoryScope.Revision:
                await RestoreAsync( redo, ct );
                break;

            case HistoryScope.None:
            case HistoryScope.Draft:
            default:
                break;
        }

        return step;
    }
}
