using Vipl.BookProof.SourceEditing;

namespace Vipl.BookProof.Formatting;

/// <summary>The editors that a style cleanup between edits leaves in place, and the work it waits for (#581).</summary>
public interface IDraftStyleHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }

    /// <summary>The cleanup of the open book, or null without one.</summary>
    DraftStyleOptimizer? Optimizer { get; }

    bool Closed { get; }

    /// <summary>Whether a command, a dialog or a file write holds the book now.</summary>
    bool Busy { get; }

    ParagraphSelection? StyleSelection { get; set; }

    void CaptureReading();

    void UpdateDocumentStatus();

    void RefreshStyles();

    void ReportFailure( Exception failure, string operation, string? message );
}

/// <summary>Adopts the style cleanup of a draft between edits. The caret in Code keeps its place, and a paragraph open in Design waits for Apply.</summary>
public sealed class DraftStylePass( IDraftStyleHost host )
{
    private readonly SuppressionScope _paused = new();
    private readonly SuppressionScope _adopting = new();

    /// <summary>The latest queued pass; the settled wait takes it (TD-87, #640).</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Follows the drafts of the book that opened.</summary>
    public void Observe() => host.Optimizer?.RefreshRequested += Queue;

    public void Queue()
    {
        if ( !host.Closed && !_paused.Suppressed && !_adopting.Suppressed && host.Optimizer is { } optimizer )
        {
            Completion = RunAsync( optimizer );
        }
    }

    /// <summary>Drops the pending cleanup and starts none until the returned scope ends, because the whole book is optimized meanwhile.</summary>
    public IDisposable Pause()
    {
        host.Optimizer?.Reset();
        return _paused.Enter();
    }

    private async Task RunAsync( DraftStyleOptimizer optimizer )
    {
        try
        {
            await optimizer.QueueAsync( Adopt );
        }
        catch ( Exception error )
        {
            if ( !host.Closed && ReferenceEquals( host.Optimizer, optimizer ) )
            {
                host.ReportFailure( error, FormattingText.OptimizeStyles, null );
            }
        }
    }

    private bool Adopt( DraftStyleOptimization result )
    {
        if ( host.Closed || host.Busy || _paused.Suppressed )
            return false;
        host.CaptureReading();
        var ( session, revision, path ) = ( host.Session, host.Views[ BookSide.Revision ], result.File.Path );
        var buffer = session.FindBuffer( BookSide.Revision, path );
        // A Design editor retains DOM node identities while typing. Its pending cleanup is adopted with Apply instead.
        if ( buffer is not null && revision.HasCurrentDesign( buffer ) && session.Workspace.ViewFor( buffer.Side, path ).ActiveSubview == EditorView.Design )
            return false;
        var editor = buffer is null ? null : revision.Editors.GetValueOrDefault( path );
        var selection = editor is null ? default : SourceSelection.Capture( editor );
        using ( _adopting.Enter() )
        {
            if ( !session.ApplyDraftStyleOptimization( result ) )
                return false;
            if ( editor is not null && buffer is not null && host.Views.IsCurrent( buffer, editor ) )
            {
                new SourceSelection( result.File.MapOffset( selection.Anchor ), result.File.MapOffset( selection.Active ) ).Restore( editor );
                host.Linked.RestoreCodeViewport( buffer.Side, session.Workspace.ViewFor( buffer.Side, path ).CodeReading );
            }
            if ( host.StyleSelection is { Side: BookSide.Revision } selected && selected.Path == path )
            {
                host.StyleSelection = selected with
                {
                    Revision = session.Open( BookSide.Revision, path ).Revision
                };
            }
            host.UpdateDocumentStatus();
            host.RefreshStyles();
            return true;
        }
    }
}
