namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingSettingsDialog : StudioDialog
{
    internal ProofingSettingsDialog( ProofingSettings current )
    {
        Title = UiText.RibbonProofingOptions;
        Classes.Add( "studio-presentation-dialog" );
        var scope = ChoiceField( "ProofingDefaultScope",
            [ new( ProofingScopeKind.Book, UiText.RibbonEntireBook ), new( ProofingScopeKind.Section, UiText.RibbonCurrentSection ),
                new( ProofingScopeKind.Selection, UiText.OptimizationSelection ) ],
            current.DefaultScope,
            UiText.ProofingDefaultScope );
        var provider = ChoiceField( "ProofingOcrProvider",
            [ new( OcrProofingProvider.BuiltIn, UiText.BuiltInOcrProvider ), new( OcrProofingProvider.Disabled, UiText.ProofingProviderDisabled ) ],
            current.OcrProvider, UiText.ProofingOcrProvider );
        var ocr = Check( "ProofingOcrEnabled", UiText.RibbonOcrChecks, current.CheckOcr );
        var spelling = Check( "ProofingSpellingEnabled", UiText.RibbonSpelling, current.CheckSpelling );
        var grammar = Check( "ProofingGrammarEnabled", UiText.RibbonGrammar, current.CheckGrammar );
        var typography = Check( "ProofingTypographyEnabled", UiText.TypographyGroup, current.CheckTypography );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ProofingSettingsProjectScope ) ],
            PrimaryButton( UiText.Apply, Selected ),
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    StudioControls.Text( UiText.ProofingDefaultScope ),
                    scope,
                    StudioControls.Text( UiText.ProofingOcrProvider ),
                    provider,
                    StudioControls.Text( UiText.ProofingChecksInRun ),
                    ocr,
                    spelling,
                    grammar,
                    typography,
                    StudioControls.WrappedText( UiText.ProofingProviderAvailability )
                }
            } );
        return;

        CheckBox Check( string name, string label, bool value ) => Register( name, new CheckBox
        {
            Content = label,
            IsChecked = value
        }, label );

        ProofingSettings Selected() => new( ( ( DialogOption<ProofingScopeKind> ) scope.SelectedItem! ).Value,
            ( ( DialogOption<OcrProofingProvider> ) provider.SelectedItem! ).Value,
            ocr.IsChecked == true,
            spelling.IsChecked == true,
            grammar.IsChecked == true,
            typography.IsChecked == true,
            current.Live );
    }
}
