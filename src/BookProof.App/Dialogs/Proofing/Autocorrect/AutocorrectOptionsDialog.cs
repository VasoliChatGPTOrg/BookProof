namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class AutocorrectOptionsDialog : StudioDialog
{
    internal AutocorrectOptionsDialog( AutocorrectOptions options )
    {
        Title = UiText.RibbonAutocorrectOptions;
        Classes.Add( "studio-ribbon-notice" );
        SizeToContent = SizeToContent.WidthAndHeight;
        var enabled = Option( "AutocorrectEnabled", UiText.AutocorrectEnabled, options.Enabled );
        var casing = Option( "AutocorrectCase", UiText.AutocorrectPreserveCase, options.PreserveCase );
        var punctuation = Option( "AutocorrectPunctuation", UiText.AutocorrectIncludePunctuation, options.IncludePunctuation );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.AutocorrectOptionsHelp ) ],
            PrimaryButton( UiText.Apply, () => new AutocorrectOptions( enabled.IsChecked == true, casing.IsChecked == true, punctuation.IsChecked == true ) ),
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { enabled, casing, punctuation }
            } );
        return;

        CheckBox Option( string name, string label, bool selected ) => Register( name, new CheckBox
        {
            Content = label,
            IsChecked = selected
        }, label );
    }
}
