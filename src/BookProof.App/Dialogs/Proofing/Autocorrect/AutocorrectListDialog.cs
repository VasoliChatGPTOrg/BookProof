namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed record AutocorrectListChoice( List<AutocorrectRule> Rules, bool Import = false );

internal sealed class AutocorrectListDialog : StudioDialog
{
    internal AutocorrectListDialog( IReadOnlyList<AutocorrectRule> rules, string? error )
    {
        Title = UiText.RibbonAutocorrectReplacementLists;
        Classes.Add( "studio-typography-dialog" );
        var input = Register( "AutocorrectRules", new TextBox
        {
            Text = AutocorrectRule.Text( rules ),
            AcceptsReturn = true,
            AcceptsTab = true,
            Classes = { "studio-typography-rules" }
        }, Title );
        var message = StudioControls.WrappedText( error ?? "" );
        List<AutocorrectRule>? draft = null;
        var save = PrimaryButton( UiText.Apply, () => draft is null ? null : new AutocorrectListChoice( draft ) );
        var import = ActionButton( "AutocorrectImport", UiText.RibbonImport, () =>
        {
            if ( draft is not null )
            {
                Close( new AutocorrectListChoice( draft, true ) );
            }
        } );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.AutocorrectListHelp ) ], save,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { input, message, import }
            } );
        input.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBox.TextProperty )
            {
                Validate( null );
            }
        };
        Validate( error );

        void Validate( string? currentError )
        {
            try
            {
                draft = AutocorrectRule.Parse( input.Text ?? "" );
                message.Text = currentError ?? "";
            }
            catch ( InvalidDataException invalid )
            {
                draft = null;
                message.Text = invalid.Message;
            }
            save.IsEnabled = import.IsEnabled = draft is not null;
        }
    }
}
