using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task ManageProofingDictionariesAsync() => RunProofingProjectDialogAsync( "manage-dictionaries",
        async ( _, _, Current, _ ) =>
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
            ReplaceProjectDictionary( choice.Project );
        }
        UpdateContentCommands();
    } );

    private void ReplaceProjectDictionary( IEnumerable<ProofingTerm> terms )
    {
        var queue = CurrentProofingQueue;
        State.ProjectDictionary = [ .. terms ];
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

    private string? AddProofingTermUnavailable() => ProofingOptionsUnavailable() ?? InlineFormattingUnavailable();

    private Task AddProofingTermAsync( string command ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var fallback = input.Source.Book.Metadata.FirstOrDefault( item => item.Name == "language" )?.Value;
        var selected = await Task.Run( () => ProofingTerm.CaptureSelection( input.Source.Text, input.Range.Anchor, input.Range.Active, fallback, work.Token ), work.Token );
        if ( !Current() )
            return;
        var personal = command == "add-personal-word";
        IReadOnlyList<ProofingTerm> dictionary = personal ? _runtime.PersonalDictionary.Refresh() : State.ProjectDictionary.ToArray();
        var title = personal ? UiText.RibbonPersonalDictionary : UiText.RibbonProjectDictionary;
        var dialog = new ProofingTermDialog( title, selected.Text, selected.Language );
        if ( await dialog.ShowDialog<ProofingTerm?>( this ) is not { } term || !Current() )
            return;
        if ( dictionary.Any( term.SameAs ) )
        {
            GlobalStatus.Text = UiText.ProofingDictionaryDuplicate;
            return;
        }
        ProofingTerm[] updated = [ .. dictionary, term ];
        if ( personal )
        {
            _runtime.PersonalDictionary.Replace( dictionary, updated );
        }
        else
        {
            ReplaceProjectDictionary( updated );
        }
        UpdateContentCommands();
        GlobalStatus.Text = UiText.ProofingDictionaryTermAdded;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private bool IsKnownProofingTerm( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
        _runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );
}
