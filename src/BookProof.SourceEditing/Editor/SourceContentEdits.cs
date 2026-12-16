using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Supplies the live edit guards and the Design view updates for a source transformation.</summary>
public interface ISourceEditHost
{
    EditingSession Session { get; }
    SourceSelectionState Selections { get; }
    bool CanEdit { get; }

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
