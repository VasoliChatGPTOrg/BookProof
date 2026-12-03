namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingTermDialog : StudioDialog
{
    private ProofingTerm? _term;

    internal ProofingTermDialog( string scope, string currentTerm, string currentLanguage )
    {
        Title = scope;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var term = TextField( "ProofingNewTerm", currentTerm, UiText.ProofingDictionaryTerm );
        var language = TextField( "ProofingTermLanguage", currentLanguage, UiText.Language );
        var validation = StudioControls.WrappedText( "" );
        var apply = PrimaryButton( UiText.Apply, () => _term );
        Content = ScrollingForm( [ DialogTitle( Title ) ],
            apply,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    StudioControls.Text( UiText.ProofingDictionaryTerm ), term, StudioControls.Text( UiText.Language ), language, validation
                }
            } );
        term.PropertyChanged += ValidateText;
        language.PropertyChanged += ValidateText;
        Validate();

        void ValidateText( object? sender, Avalonia.AvaloniaPropertyChangedEventArgs change )
        {
            if ( change.Property == TextBox.TextProperty )
            {
                Validate();
            }
        }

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
