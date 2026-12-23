using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class SourceBuffer
{
    private const int HistoryLimit = 256;
    private const long HistoryByteLimit = 8 * 1024 * 1024;

    /// <summary>The order of this buffer's edits among all steps of its session.</summary>
    internal HistoryClock Clock { private get; init; } = new();

    private sealed record DraftEdit( long Order, int Offset, string Removed, string Inserted, bool BeforeXhtml, bool AfterXhtml, string? BeforePreview, string? AfterPreview )
    {
        internal long Bytes => 2L * ( Removed.Length + Inserted.Length + ( BeforePreview?.Length ?? 0 ) + ( AfterPreview?.Length ?? 0 ) );
    }

    private readonly List<DraftEdit> _history = [];
    private int _historyPosition;
    private long _historyBytes;

    public bool CanUndo => !ReadOnly && _historyPosition > 0;

    public bool CanRedo => !ReadOnly && _historyPosition < _history.Count;

    /// <summary>When the edit was made that Undo would take back or Redo would bring back, or null without such an edit.</summary>
    internal long? NextStep( bool redo ) => ( redo ? CanRedo : CanUndo ) ? _history[ redo ? _historyPosition : _historyPosition - 1 ].Order : null;

    public SourceSpan? LatestDraftChange => _historyPosition == _history.Count && _historyPosition > 0
        ? new( _history[ ^ 1 ].Offset, _history[ ^ 1 ].Inserted.Length ) : null;

    /// <summary>Folds proven background cleanup into the latest user edit instead of adding an Undo step.</summary>
    internal void NormalizeLatestDraft( SourceFileTransformation transformation )
    {
        var source = transformation.After;
        if ( ReadOnly || Error is not null || LatestDraftChange is null )
        {
            throw new BookOperationRefusedException( ProjectsErrors.OptimizationTargetChanged );
        }
        var edit = _history[ ^ 1 ];
        var before = Draft.Remove( edit.Offset, edit.Inserted.Length ).Insert( edit.Offset, edit.Removed );
        RequireValidSource( source );
        _history.RemoveAt( _history.Count - 1 );
        _historyPosition --;
        _historyBytes -= edit.Bytes;
        Draft = source;
        Revision ++;
        ValidateCurrent();
        RecordDraftEdit( edit.Order, before, edit.BeforeXhtml, edit.BeforePreview );
        NotifySourceChanged( transformation );
    }

    private static DraftEdit Difference( long order, string before, string after, bool beforeXhtml, bool afterXhtml, string? beforePreview, string? afterPreview )
    {
        var range = ChangedRange( before, after );
        return new( order,
            range.Offset,
            before.Substring( range.Offset, range.Length + before.Length - after.Length ),
            after.Substring( range.Offset, range.Length ),
            beforeXhtml,
            afterXhtml,
            beforePreview,
            afterPreview );
    }

    public static SourceSpan ChangedRange( string before, string after ) => SourceText.ChangedRange( before, after );

    private void RecordDraftEdit( long order, string before, bool beforeXhtml, string? beforePreview )
    {
        for ( var i = _history.Count - 1; i >= _historyPosition; i -- )
        {
            _historyBytes -= _history[ i ].Bytes;
            _history.RemoveAt( i );
        }
        var edit = Difference( order, before, Draft, beforeXhtml, RequiresXhtml, beforePreview, Error is null ? null : ValidPreview );
        _history.Add( edit );
        _historyBytes += edit.Bytes;
        _historyPosition ++;
        // Retain the latest large edit; older history is bounded by both count and retained text size.
        while ( _history.Count > 1 && ( _history.Count > HistoryLimit || _historyBytes > HistoryByteLimit ) )
        {
            _historyBytes -= _history[ 0 ].Bytes;
            _history.RemoveAt( 0 );
            _historyPosition --;
        }
    }

    private void ClearDraftHistory()
    {
        _history.Clear();
        _historyPosition = 0;
        _historyBytes = 0;
    }

    internal bool RestoreDraftHistory( bool redo )
    {
        if ( ReadOnly )
        {
            throw new BookOperationRefusedException( ProjectsErrors.TheOriginalIsReadOnly );
        }

        if ( redo ? !CanRedo : !CanUndo )
            return false;
        var edit = _history[ redo ? _historyPosition : _historyPosition - 1 ];
        var expected = redo ? edit.Removed : edit.Inserted;
        var replacement = redo ? edit.Inserted : edit.Removed;
        if ( edit.Offset > Draft.Length - expected.Length || !Draft.AsSpan( edit.Offset, expected.Length ).SequenceEqual( expected ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.DraftHistoryNoLongerMatchesTheSource );
        }

        Draft = Draft.Remove( edit.Offset, expected.Length ).Insert( edit.Offset, replacement );
        RequiresXhtml = redo ? edit.AfterXhtml : edit.BeforeXhtml;
        if ( ( redo ? edit.AfterPreview : edit.BeforePreview ) is { } preview )
        {
            ValidPreview = preview;
        }

        ValidateCurrent();
        _historyPosition += redo ? 1 : - 1;
        Revision ++;
        Changed?.Invoke( this, EventArgs.Empty );
        return true;
    }

    private void RebaseDraftHistory( string source )
    {
        var order = NextStep( false ) ?? Clock.Next();
        ClearDraftHistory();
        if ( Draft != source )
        {
            RecordDraftEdit( order, source, RequiresXhtml, null );
        }
    }
}

public sealed partial class EditingSession
{
    public bool UndoDraft( SourceBuffer buffer ) => RestoreDraft( buffer, false );

    public bool RedoDraft( SourceBuffer buffer ) => RestoreDraft( buffer, true );

    private bool RestoreDraft( SourceBuffer buffer, bool redo )
    {
        return Buffers.Contains( buffer ) ? buffer.RestoreDraftHistory( redo ) : throw new InvalidOperationException( ProjectsErrors.BufferBelongsToAnotherSession );
    }
}
