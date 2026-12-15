namespace Vipl.BookProof.Proofing;

public sealed class ProofingTermDialog : DialogView
{
    private ProofingTerm? _term;

    public ProofingTermDialog( string scope, string currentTerm, string currentLanguage )
    {
        Title = scope;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var term = Forms.TextField( "ProofingNewTerm", currentTerm, ProofingText.ProofingDictionaryTerm );
        var language = Forms.TextField( "ProofingTermLanguage", currentLanguage, ControlsText.Language );
        var validation = WrappedText( "" );
        var apply = Forms.PrimaryButton( ControlsText.Apply, () => _term );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ],
            apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( ProofingText.ProofingDictionaryTerm ), term, Text( ControlsText.Language ), language, validation
                }
            } );
        term.WhenTextChanges( Validate );
        language.WhenTextChanges( Validate );
        Validate();
        return;

        void Validate()
        {
            try
            {
                _term = ProofingTerm.Create( language.Text ?? "", term.Text ?? "" );
                validation.Text = "";
            }
            catch ( InvalidDataException error )
            {
                _term = null;
                validation.Text = error.Message;
            }
            apply.IsEnabled = _term is not null;
        }
    }
}
