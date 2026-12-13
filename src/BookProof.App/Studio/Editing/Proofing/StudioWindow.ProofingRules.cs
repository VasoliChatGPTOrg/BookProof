using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditProofingRulesAsync() => RunProofingProjectDialogAsync( "proof-rules",
        async ( _, book, isCurrent, token ) =>
    {
        var sources = CaptureRevisionTextSources( book );
        var metadata = book.Metadata.Where( item => item.Name == "language" ).Select( item => item.Value ).ToArray();
        var languages = await Task.Run( () => sources
            .SelectMany( source => ContentLanguages.Read( source.Path, source.Text, token ) )
            .Select( use => use.Language )
            .Concat( metadata )
            .Where( tag => !string.IsNullOrWhiteSpace( tag ) )
                .OfType<string>()
                .Distinct( StringComparer.OrdinalIgnoreCase )
                .Order( StringComparer.OrdinalIgnoreCase )
                .ToArray(),
            token );
        if ( !isCurrent() )
            return;
        var rules = State.DisabledProofingRules;
        var choice = await new ProofingRulesDialog( languages, rules ).ShowDialog<ProofingRuleSetting[]?>( this );
        if ( choice is null || !isCurrent() || rules.ToHashSet().SetEquals( choice ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingRules = [ .. choice ] );
        UpdateContentCommands();
    } );

    private Task RunProofingProjectDialogAsync( string command, Func<EditingSession, Book, Func<bool>, CancellationToken, Task> show ) =>
        _sourceEdits.RunAsync( work =>
        {
            if ( CommandRefused( command ) || ActiveProofing?.CaptureProject() is not { } project )
                return Task.CompletedTask;
            return show( project.Session, project.Book, () => work.IsCurrent && !_closed && project.IsCurrent(), work.Token );
        } );

    private void ChangeProofingSettings( Action change )
    {
        var queue = CurrentProofingQueue;
        change();
        Session.Touch();
        if ( queue is not null )
        {
            _proofingQueue = queue with
            {
                Request = queue.Request with
                {
                    Version = Session.ChangeVersion
                }
            };
        }
    }
}
