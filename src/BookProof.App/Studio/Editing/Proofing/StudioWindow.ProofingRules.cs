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
            token ).ConfigureAwait(false);
        if ( !isCurrent() )
            return;
        var rules = State.DisabledProofingRules;
        var choice = await new ProofingRulesDialog( languages, rules ).ShowDialog<ProofingRuleSetting[]?>( this ).ConfigureAwait(false);
        if ( choice is null || !isCurrent() || rules.ToHashSet().SetEquals( choice ) )
            return;
        ChangeProofingSettings( () => State.DisabledProofingRules = [ .. choice ] );
        UpdateContentCommands();
    } );

    private Task RunProofingProjectDialogAsync( string command, Func<EditingSession, Book, Func<bool>, CancellationToken, Task> show ) =>
        _sourceEdits.RunAsync( work =>
        {
            if ( CommandRefused( command ) )
                return Task.CompletedTask;
            var session = Session;
            var book = session.Project.After!;
            var version = session.ChangeVersion;
            return show( session, book, Current, work.Token );

            bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && ReferenceEquals( book, Session.Project.After ) &&
                version == session.ChangeVersion;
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
