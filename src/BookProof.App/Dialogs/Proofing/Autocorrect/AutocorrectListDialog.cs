
namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed record AutocorrectListChoice( List<AutocorrectRule> Rules, bool Import = false );

internal sealed class AutocorrectListDialog : StudioDialog
{
    private List<AutocorrectRule>? _draft;

    internal AutocorrectListDialog( IReadOnlyList<AutocorrectRule> rules, string? error )
    {
        Title = UiText.RibbonAutocorrectReplacementLists;
        Classes.Add( StudioClasses.TypographyDialog );
        var input = Register( "AutocorrectRules", new TextBox
        {
            Text = AutocorrectRule.Text( rules ),
            AcceptsReturn = true,
            AcceptsTab = true,
            Classes = { StudioClasses.TypographyRules }
        }, Title );
        var message = WrappedText( error ?? "" );
        var save = PrimaryButton( UiText.Apply, () => _draft is null ? null : new AutocorrectListChoice( _draft ) );
        var import = ActionButton( "AutocorrectImport", ControlsText.RibbonImport, () =>
        {
            if ( _draft is not null )
            {
                Close( new AutocorrectListChoice( _draft, true ) );
            }
        } );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.AutocorrectListHelp ) ], save,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { input, message, import }
            } );
        input.WhenTextChanges( () => Validate( null ) );
        Validate( error );
        return;

        void Validate( string? currentError )
        {
            try
            {
                _draft = AutocorrectRule.Parse( input.Text ?? "" );
                message.Text = currentError ?? "";
            }
            catch ( InvalidDataException invalid )
            {
                _draft = null;
                message.Text = invalid.Message;
            }
            save.IsEnabled = import.IsEnabled = _draft is not null;
        }
    }
}
