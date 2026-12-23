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
        var available = redo ? CanRedo : CanUndo;
        if ( active?.NextStep( redo ) is { } edit && !( available && IsNextMark( _history.Peek( redo ), edit, redo ) ) )
            return new( HistoryScope.Draft, active.Path );
        if ( HasDrafts && ( !available || !PreservesDrafts( _history.Peek( redo ) ) ) )
            return new( HistoryScope.PendingDrafts );
        return new( available ? HistoryScope.Revision : HistoryScope.None );
    }

    /// <summary>
    /// A highlight, a note or ink never waits for a draft, so it goes before the text when it was made after that text was typed (#438, #439). Redo goes the
    /// other way.
    /// </summary>
    private static bool IsNextMark( Snapshot step, long edit, bool redo ) =>
        ( step.Annotations is not null || step.Ink is not null ) && ( redo ? step.Order < edit : step.Order > edit );

    public HistoryOverview CaptureHistory( SourceBuffer? active ) => new( DescribeHistory( active, false ),
        DescribeHistory( active, true ),
        _history.UndoCount,
        _history.RedoCount,
        HistoryBytes,
        TrimmedHistoryCount,
        [ .. Buffers
            .Where( buffer => !buffer.ReadOnly )
            .Select( buffer => buffer.CaptureEditState() ) ] );

    /// <summary>Steps the active source's shared draft history, a later mark of the reader, or one committed Revision transaction when all drafts are resolved.</summary>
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
