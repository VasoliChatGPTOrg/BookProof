namespace Vipl.BookProof.Proofing;

public sealed class ProofingRulesDialog : DialogView
{
    public ProofingRulesDialog( string[] languages, IReadOnlyList<ProofingRuleSetting> disabled )
    {
        Title = ProofingText.RibbonProofingRules;
        Classes.Add( StudioClasses.PresentationDialog );
        var settings = disabled.ToHashSet();
        var language = Forms.ChoiceField( "ProofingRuleLanguage", [ new( null, ProofingText.ProofingRulesAllLanguages ),
            .. languages.Select( tag => new DialogOption<string?>( tag, tag ) ) ], null, ControlsText.Language );
        var rules = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children = { language, rules }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.ProofingRulesHelp ) ],
            Forms.PrimaryButton( ControlsText.Apply, () => settings.OrderBy( item => item.Rule ).ThenBy( item => item.Language, StringComparer.Ordinal ).ToArray() ),
            fields );
        language.SelectionChanged += ( _, _ ) => Refresh();
        Refresh();
        return;

        void Refresh()
        {
            var tag = ( ( DialogOption<string?> ) language.SelectedItem! ).Value;
            rules.Children.Clear();
            rules.Children.Add( Text( ProofingText.BuiltInOcrProvider ) );
            Add( ProofingRuleKind.OcrLineWrap, ProofingText.PossibleOcrLineWrap );
            Add( ProofingRuleKind.OcrLookalike, ProofingText.PossibleOcrLookalike );
            Add( ProofingRuleKind.OcrRepetition, ProofingText.PossibleOcrRepetition );
            rules.Children.Add( Text( ProofingText.TypographyGroup ) );
            Add( ProofingRuleKind.PresentationLigature, ProofingText.ProofingLigatureRule );
            return;

            void Add( ProofingRuleKind kind, string label )
            {
                var setting = new ProofingRuleSetting( kind, tag );
                var check = new CheckBox
                {
                    Content = label,
                    IsChecked = !settings.Contains( setting )
                };
                check.IsCheckedChanged += ( _, _ ) =>
                {
                    if ( check.IsChecked == true )
                    {
                        settings.Remove( setting );
                    }
                    else
                    {
                        settings.Add( setting );
                    }
                };
                rules.Children.Add( check );
            }
        }
    }
}
