using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task ManageProofingDictionariesAsync() => RunProofingProjectDialogAsync( "manage-dictionaries",
        async ( session, _, Current, _ ) =>
    {
        var project = State.ProjectDictionary.ToArray();
        var personal = _runtime.PersonalDictionary.Refresh();
        var choice = await new ProofingDictionariesDialog( project, personal ).ShowDialog<ProofingDictionariesEdit?>( this );
        if ( choice is null || !Current() )
            return;
        if ( !personal.SequenceEqual( choice.Personal ) )
        {
            _runtime.PersonalDictionary.Replace( personal, choice.Personal );
        }
        if ( !project.SequenceEqual( choice.Project ) )
        {
            var queue = CurrentProofingQueue;
            State.ProjectDictionary = [ .. choice.Project ];
            session.Touch();
            if ( queue is not null )
            {
                _proofingQueue = queue with
                {
                    Request = queue.Request with
                    {
                        Version = session.ChangeVersion
                    }
                };
            }
        }
        UpdateContentCommands();
    } );

    private bool IsKnownProofingTerm( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
        _runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );
}
