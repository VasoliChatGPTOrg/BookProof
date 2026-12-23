using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Supplies the live edit guards and the Design view updates for a source transformation.</summary>
public interface ISourceEditHost
{
    EditingSession Session { get; }
    SourceSelectionState Selections { get; }
    bool CanEdit { get; }

    NativeCodeEditor? FindEditor( SourceBuffer buffer );

    bool CommandRefused( string command );

    void SetContentSelection( SourceBuffer buffer, SourceStructureResult result );

    Task RefreshAfterDraftEditAsync();

    void Report( string message );

    void UpdateDocumentStatus();
}

/// <summary>Runs content dialogs and applies their edits to the originating Code or Design selection.</summary>
public sealed class SourceContentEdits( ISourceEditHost host, SourceCommandWorkflows commands, LatestOperation transforms )
{
    private SourceSelectionState Selections => host.Selections;

    public string? Unavailable( bool writable, Func<string, string> text )
    {
        var session = host.Session;
        var state = session.Workspace;
        var buffer = session.ActiveBuffer;
        var html = Selections.ActiveHtml;
        if ( writable && ( !html || state.ActiveSide != BookSide.Revision || buffer is not { ReadOnly: false } ) )
            return text( "SelectAWritableRevisionXHTMLResourceFirst" );
        if ( !html || buffer is null )
            return text( "SelectXhtmlForFormatting" );
        if ( buffer.Error is not null )
            return text( "FixTheInvalidSourceDraftBeforeTransformingIt" );
        if ( Selections.UsesCode )
            return host.FindEditor( buffer ) is null ? text( "SelectWritableRevisionXHTMLInCodeOrSplitFirst" ) : null;
        var view = state.ViewFor( buffer.Side, buffer.Path );
        return view.Selection is not null || view.Position is not null ? null : text( "SelectARevisionParagraphInDesignOrCodeFirst" );
    }

    /// <summary>Whether text is selected in the active source, not only a place in it.</summary>
    public bool HasSelectedText
    {
        get
        {
            if ( host.Session.ActiveBuffer is not { } buffer )
                return false;
            if ( Selections.UsesCode )
                return host.FindEditor( buffer ) is { SelectionLength: > 0 };
            return host.Session.Workspace.ViewFor( buffer.Side, buffer.Path ).Selection is { } selection && selection.Anchor != selection.Active;
        }
    }

    public bool IsCurrent( ContentSelection input )
        => host.CanEdit && Selections.IsCurrent( input );

    /// <summary>Gives a feature the selection as one edit that knows when its place or its command is no longer the current one.</summary>
    public Task RunAsync( string command, Func<IContentEdit, Task> edit ) => commands.RunAsync( work =>
        host.CommandRefused( command ) ? Task.CompletedTask : edit( new ContentEdit( this, host, Selections.Capture(), work ) ) );

    /// <summary>Selects a range of the active source in the view the reader works in.</summary>
    public void SelectRange( int start, int end )
    {
        var input = Selections.Peek();
        RestoreContentResultSelection( input, new( input.Source.Text, start, end ) );
    }

    /// <summary>A transaction already wrote its result. Restore the range only in the originating resource.</summary>
    public async Task ShowTransactionAsync( ContentSelection input, SourceStructureResult result, string status )
    {
        // A commit replaces the Book but retains open buffers. Opening another book at the same path retires them.
        var buffer = input.Source.Buffer;
        if ( !ReferenceEquals( host.Session, input.Source.Session ) || !ReferenceEquals( host.Session.FindBuffer( buffer.Side, buffer.Path ), buffer ) )
            return;
        var source = Selections.CaptureSource( buffer );
        if ( !Selections.IsLive( source ) )
            return;
        if ( Selections.OwnsSource( source ) )
        {
            host.SetContentSelection( source.Buffer, result );
        }
        await host.RefreshAfterDraftEditAsync();
        if ( !Selections.IsLive( source ) || !source.DraftUnchanged )
            return;
        if ( Selections.OwnsSource( source ) && Selections.UsesCode && host.FindEditor( source.Buffer ) is { } editor )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( editor, true );
        }
        host.Report( status );
    }

    public async Task<bool> TransformAsync( ContentSelection input, Func<string, int, int, CancellationToken, SourceStructureResult> transform, string status, Func<bool>? stillCurrent = null )
    {
        using var work = transforms.Begin();
        SourceStructureResult result;
        try
        {
            result = await Task.Run( () => transform( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ), work.Token );
        }
        catch ( OperationCanceledException ) when ( work.Token.IsCancellationRequested )
        {
            return false;
        }
        if ( !work.IsCurrent || !IsCurrent( input ) || stillCurrent?.Invoke() == false )
            return false;
        if ( result.Text == input.Source.Text )
        {
            RestoreContentResultSelection( input, result );
            host.Report( SourceEditingText.ContentSelectionUnchanged );
            return true;
        }
        if ( !await ApplyAsync( input, result ) )
            return false;
        host.Report( status );
        host.UpdateDocumentStatus();
        return true;
    }

    public async Task<bool> ApplyAsync( ContentSelection input, SourceStructureResult result )
    {
        var buffer = input.Source.Buffer;
        if ( input.Source is SourceContext code )
        {
            if ( !Selections.UsesCode || !Selections.IsCurrentCode( code ) )
                return false;
            code.Editor.Document.Replace( 0, code.Editor.Document.TextLength, result.Text );
            RestoreContentResultSelection( input, result );
        }
        else
        {
            if ( !Selections.IsCurrentDesign( input ) )
                return false;
            host.Session.UpdateDraft( buffer, result.Text );
            RestoreContentResultSelection( input, result );
            await host.RefreshAfterDraftEditAsync();
        }
        return true;
    }

    private void RestoreContentResultSelection( ContentSelection input, SourceStructureResult result )
    {
        if ( input.Source is SourceContext code )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( code.Editor, true );
        }
        else
        {
            host.SetContentSelection( input.Source.Buffer, result );
        }
    }

    private sealed class ContentEdit( SourceContentEdits edits, ISourceEditHost host, ContentSelection selection, LatestOperation.Ticket work ) : IContentEdit
    {
        private readonly long _version = selection.Source.Session.ChangeVersion;

        public EditingSession Session => selection.Source.Session;

        public Book Book => selection.Source.Book;

        public SourceBuffer Buffer => selection.Source.Buffer;

        public string Text => selection.Source.Text;

        public int Anchor => selection.Range.Anchor;

        public int Active => selection.Range.Active;

        public ValidationProfile Profile { get; } = selection.Source.Session.Project.Profile;

        public CancellationToken Cancellation => work.Token;

        public DocumentSelection? DesignRange => selection.Design;

        public bool IsCurrent => work.IsCurrent && edits.IsCurrent( selection ) && Session.ChangeVersion == _version;

        public bool OwnsDocument => host.Selections.OwnsSource( selection.Source );

        public ( int Anchor, int Active ) ReadInsertion()
        {
            var range = SourceSelectionState.TextRange( selection );
            return ( range.Anchor, range.Active );
        }

        public async Task<bool> TransformAsync( Func<string, int, int, CancellationToken, SourceStructureResult> change, string status ) =>
            IsCurrent && await edits.TransformAsync( selection, change, status, () => IsCurrent );

        public Task ShowAsync( SourceStructureResult written, string status ) => edits.ShowTransactionAsync( selection, written, status );

        public void Report( string status ) => host.Report( status );
    }
}
