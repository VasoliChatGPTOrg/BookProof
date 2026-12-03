namespace Vipl.BookProof.Core;

public sealed partial class SourceBuffer
{
    private const int HistoryLimit = 256;
    private const long HistoryByteLimit = 8 * 1024 * 1024;

    private sealed record DraftEdit( int Offset, string Removed, string Inserted, bool BeforeXhtml, bool AfterXhtml, string? BeforePreview, string? AfterPreview )
    {
        internal long Bytes => 2L * ( Removed.Length + Inserted.Length + ( BeforePreview?.Length ?? 0 ) + ( AfterPreview?.Length ?? 0 ) );
    }

    private readonly List<DraftEdit> _history = [];
    private int _historyPosition;
    private long _historyBytes;

    public bool CanUndo => !ReadOnly && _historyPosition > 0;

    public bool CanRedo => !ReadOnly && _historyPosition < _history.Count;

    internal SourceSpan? LatestDraftChange => _historyPosition == _history.Count && _historyPosition > 0
        ? new( _history[ ^ 1 ].Offset, _history[ ^ 1 ].Inserted.Length ) : null;

    /// <summary>Folds proven background cleanup into the latest user edit instead of adding an Undo step.</summary>
    internal void NormalizeLatestDraft( SourceFileTransformation transformation )
    {
        var source = transformation.After;
        if ( ReadOnly || Error is not null || LatestDraftChange is null )
        {
            throw new BookOperationRefusedException( ErrorText.OptimizationTargetChanged );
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
        RecordDraftEdit( before, edit.BeforeXhtml, edit.BeforePreview );
        NotifySourceChanged( transformation );
    }

    private static DraftEdit Difference( string before, string after, bool beforeXhtml, bool afterXhtml, string? beforePreview, string? afterPreview )
    {
        var range = ChangedRange( before, after );
        return new( range.Offset,
            before.Substring( range.Offset, range.Length + before.Length - after.Length ),
            after.Substring( range.Offset, range.Length ),
            beforeXhtml,
            afterXhtml,
            beforePreview,
            afterPreview );
    }

    internal static SourceSpan ChangedRange( string before, string after )
    {
        var start = 0;
        while ( start < before.Length && start < after.Length && before[ start ] == after[ start ] )
        {
            start ++;
        }

        var suffix = 0;
        while ( suffix < before.Length - start && suffix < after.Length - start && before[ ^ ( suffix + 1 ) ] == after[ ^ ( suffix + 1 ) ] )
        {
            suffix ++;
        }

        return new( start, after.Length - start - suffix );
    }

    private void RecordDraftEdit( string before, bool beforeXhtml, string? beforePreview )
    {
        for ( var i = _history.Count - 1; i >= _historyPosition; i -- )
        {
            _historyBytes -= _history[ i ].Bytes;
            _history.RemoveAt( i );
        }
        var edit = Difference( before, Draft, beforeXhtml, _requireXhtml, beforePreview, Error is null ? null : ValidPreview );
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
            throw new BookOperationRefusedException( ErrorText.TheOriginalIsReadOnly );
        }

        if ( redo ? !CanRedo : !CanUndo )
            return false;
        var edit = _history[ redo ? _historyPosition : _historyPosition - 1 ];
        var expected = redo ? edit.Removed : edit.Inserted;
        var replacement = redo ? edit.Inserted : edit.Removed;
        if ( edit.Offset > Draft.Length - expected.Length || !Draft.AsSpan( edit.Offset, expected.Length ).SequenceEqual( expected ) )
        {
            throw new BookOperationRefusedException( ErrorText.DraftHistoryNoLongerMatchesTheSource );
        }

        Draft = Draft.Remove( edit.Offset, expected.Length ).Insert( edit.Offset, replacement );
        _requireXhtml = redo ? edit.AfterXhtml : edit.BeforeXhtml;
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
        ClearDraftHistory();
        if ( Draft != source )
        {
            RecordDraftEdit( source, _requireXhtml, null );
        }
    }
}

public sealed partial class EditingSession
{
    public bool UndoDraft( SourceBuffer buffer ) => RestoreDraft( buffer, false );

    public bool RedoDraft( SourceBuffer buffer ) => RestoreDraft( buffer, true );

    private bool RestoreDraft( SourceBuffer buffer, bool redo )
    {
        if ( !Buffers.Contains( buffer ) )
        {
            throw new InvalidOperationException( ErrorText.BufferBelongsToAnotherSession );
        }

        return buffer.RestoreDraftHistory( redo );
    }
}
