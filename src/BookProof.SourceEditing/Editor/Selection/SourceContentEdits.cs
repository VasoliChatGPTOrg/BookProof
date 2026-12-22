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

public delegate Task<SourceStructureResult> SourceRemoval( SourceBuffer buffer, int anchor, int active, CancellationToken cancellation );

/// <summary>Runs content dialogs and applies their edits to the originating Code or Design selection.</summary>
public sealed class SourceContentEdits( ISourceEditHost host, SourceCommandWorkflows commands, LatestOperation transforms )
{
    private SourceSelectionState Selections => host.Selections;

    public string? Unavailable( bool writable, Func<string, string> text )
    {
        var session = host.Session;
        var state = session.Workspace;
        var buffer = session.FindBuffer( state.ActiveSide, state.ActivePath );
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
            var state = host.Session.Workspace;
            if ( host.Session.FindBuffer( state.ActiveSide, state.ActivePath ) is not { } buffer )
                return false;
            if ( Selections.UsesCode )
                return host.FindEditor( buffer ) is { SelectionLength: > 0 };
            return state.ViewFor( buffer.Side, buffer.Path ).Selection is { } selection && selection.Anchor != selection.Active;
        }
    }

    public bool OwnsSource( SourceSnapshot source ) => Selections.OwnsSource( source );

    public ContentSelection? Capture( string command ) => host.CommandRefused( command ) ? null : Selections.Capture();

    public bool IsCurrent( ContentSelection input )
        => host.CanEdit && Selections.IsCurrent( input );

    public Task RunDialogAsync( string command, Func<ContentDialogContext, LatestOperation.Ticket, Task> edit ) => commands.RunAsync( async work =>
    {
        if ( Capture( command ) is not { } input )
            return;
        var context = new ContentDialogContext( input, host.Session.ChangeVersion, host.Session.Project.Profile );
        await edit( context, work );
    } );

    public bool IsCurrent( ContentDialogContext context ) => IsCurrent( context.Selection ) && context.Version == host.Session.ChangeVersion;

    /// <summary>Preview and confirm a removal against the same document version and selection.</summary>
    public Task RemoveAsync( string command,
        string message,
        string stale,
        string status,
        SourceRemoval remove,
        Func<ContentSelection, LatestOperation.Ticket, Task<string>>? describe,
        Func<string, Task<bool>> confirm ) => RunDialogAsync( command,
            async ( context, work ) =>
    {
        var input = context.Selection;
        var detail = describe is null ? message : await describe( input, work );
        if ( !work.IsCurrent || !await confirm( detail ) )
            return;
        if ( !work.IsCurrent || !IsCurrent( context ) )
        {
            host.Report( stale );
            return;
        }
        var change = await remove( input.Source.Buffer, input.Range.Anchor, input.Range.Active, work.Token );
        await ShowTransactionAsync( input, change, status );
    } );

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
        if ( OwnsSource( source ) )
        {
            host.SetContentSelection( source.Buffer, result );
        }
        await host.RefreshAfterDraftEditAsync();
        if ( !Selections.IsLive( source ) || !source.DraftUnchanged )
            return;
        if ( OwnsSource( source ) && Selections.UsesCode && host.FindEditor( source.Buffer ) is { } editor )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( editor, true );
        }
        host.Report( status );
    }

    public static Task<T> DescribeAsync<T>( ContentSelection input, LatestOperation.Ticket work, Func<string, int, int, CancellationToken, T> describe )
        => Task.Run( () => describe( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ), work.Token );

    public Task<bool> TransformAsync( Func<string, int, int, CancellationToken, SourceStructureResult> transform, string status )
        => TransformAsync( Selections.Capture(), transform, status );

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
}
