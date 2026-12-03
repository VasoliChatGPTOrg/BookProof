namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingTermDialog : StudioDialog
{
    internal ProofingTermDialog( string scope, string currentTerm, string currentLanguage )
    {
        Title = scope;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var term = TextField( "ProofingNewTerm", currentTerm, UiText.ProofingDictionaryTerm );
        var language = TextField( "ProofingTermLanguage", currentLanguage, UiText.Language );
        var validation = StudioControls.WrappedText( "" );
        ProofingTerm? value = null;
        var apply = PrimaryButton( UiText.Apply, () => value );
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
                value = ProofingTerm.Create( language.Text ?? "", term.Text ?? "" );
                validation.Text = "";
            }
            catch ( InvalidDataException error )
            {
                value = null;
                validation.Text = error.Message;
            }
            apply.IsEnabled = value is not null;
        }
    }
}
