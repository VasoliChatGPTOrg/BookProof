namespace Vipl.BookProof.Proofing;

public sealed class AutocorrectOptionsDialog : DialogView
{
    public AutocorrectOptionsDialog( AutocorrectOptions options )
    {
        Title = ProofingText.RibbonAutocorrectOptions;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var enabled = Option( "AutocorrectEnabled", ProofingText.AutocorrectEnabled, options.Enabled );
        var casing = Option( "AutocorrectCase", ProofingText.AutocorrectPreserveCase, options.PreserveCase );
        var punctuation = Option( "AutocorrectPunctuation", ProofingText.AutocorrectIncludePunctuation, options.IncludePunctuation );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.AutocorrectOptionsHelp ) ],
            Forms.PrimaryButton( ControlsText.Apply, () => new AutocorrectOptions( enabled.IsChecked == true, casing.IsChecked == true, punctuation.IsChecked == true ) ),
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { enabled, casing, punctuation }
            } );
        return;

        CheckBox Option( string name, string label, bool selected ) => Forms.Register( name, new CheckBox
        {
            Content = label,
            IsChecked = selected
        }, label );
    }
}
