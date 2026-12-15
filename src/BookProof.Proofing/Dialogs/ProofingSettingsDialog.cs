
namespace Vipl.BookProof.Proofing;

public sealed class ProofingSettingsDialog : DialogView
{
    public ProofingSettingsDialog( ProofingSettings current )
    {
        Title = ProofingText.RibbonProofingOptions;
        Classes.Add( StudioClasses.PresentationDialog );
        var scope = Forms.ChoiceField( "ProofingDefaultScope",
            [ new( ProofingScopeKind.Book, ControlsText.RibbonEntireBook ), new( ProofingScopeKind.Section, ControlsText.RibbonCurrentSection ),
                new( ProofingScopeKind.Selection, ControlsText.OptimizationSelection ) ],
            current.DefaultScope,
            ProofingText.ProofingDefaultScope );
        var provider = Forms.ChoiceField( "ProofingOcrProvider",
            [ new( OcrProofingProvider.BuiltIn, ProofingText.BuiltInOcrProvider ), new( OcrProofingProvider.Disabled, ProofingText.ProofingProviderDisabled ) ],
            current.OcrProvider, ProofingText.ProofingOcrProvider );
        var ocr = Check( "ProofingOcrEnabled", ProofingText.RibbonOcrChecks, current.CheckOcr );
        var spelling = Check( "ProofingSpellingEnabled", ProofingText.RibbonSpelling, current.CheckSpelling );
        var grammar = Check( "ProofingGrammarEnabled", ProofingText.RibbonGrammar, current.CheckGrammar );
        var typography = Check( "ProofingTypographyEnabled", ProofingText.TypographyGroup, current.CheckTypography );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.ProofingSettingsProjectScope ) ],
            Forms.PrimaryButton( ControlsText.Apply, Selected ),
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( ProofingText.ProofingDefaultScope ),
                    scope,
                    Text( ProofingText.ProofingOcrProvider ),
                    provider,
                    Text( ProofingText.ProofingChecksInRun ),
                    ocr,
                    spelling,
                    grammar,
                    typography,
                    WrappedText( ProofingText.ProofingProviderAvailability )
                }
            } );
        return;

        CheckBox Check( string name, string label, bool value ) => Forms.Register( name, new CheckBox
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
