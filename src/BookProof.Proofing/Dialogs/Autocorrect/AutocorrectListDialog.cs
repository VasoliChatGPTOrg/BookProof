namespace Vipl.BookProof.Proofing;

public sealed record AutocorrectListChoice( List<AutocorrectRule> Rules, bool Import = false );

public sealed class AutocorrectListDialog : DialogView
{
    private List<AutocorrectRule>? _draft;

    public AutocorrectListDialog( IReadOnlyList<AutocorrectRule> rules, string? error )
    {
        Title = ProofingText.RibbonAutocorrectReplacementLists;
        Classes.Add( StudioClasses.TypographyDialog );
        var input = Forms.Register( "AutocorrectRules", new TextBox
        {
            Text = AutocorrectRule.Text( rules ),
            AcceptsReturn = true,
            AcceptsTab = true,
            Classes = { StudioClasses.TypographyRules }
        }, Title );
        var message = Announced( WrappedText( error ?? "" ) );
        var save = Forms.PrimaryButton( ControlsText.Apply, () => _draft is null ? null : new AutocorrectListChoice( _draft ) );
        var import = Forms.ActionButton( "AutocorrectImport", ControlsText.RibbonImport, () =>
        {
            if ( _draft is not null )
            {
                Close( new AutocorrectListChoice( _draft, true ) );
            }
        } );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.AutocorrectListHelp ) ], save,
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
