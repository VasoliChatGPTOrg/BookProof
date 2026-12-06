namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingRulesDialog : StudioDialog
{
    internal ProofingRulesDialog( string[] languages, IReadOnlyList<ProofingRuleSetting> disabled )
    {
        Title = UiText.RibbonProofingRules;
        Classes.Add( "studio-presentation-dialog" );
        var settings = disabled.ToHashSet();
        var language = ChoiceField<string?>( "ProofingRuleLanguage", [ new( null, UiText.ProofingRulesAllLanguages ),
            .. languages.Select( tag => new DialogOption<string?>( tag, tag ) ) ], null, UiText.Language );
        var rules = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children = { language, rules }
        };
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ProofingRulesHelp ) ],
            PrimaryButton( UiText.Apply, () => settings.OrderBy( item => item.Rule ).ThenBy( item => item.Language, StringComparer.Ordinal ).ToArray() ),
            fields );
        language.SelectionChanged += ( _, _ ) => Refresh();
        Refresh();
        return;

        void Refresh()
        {
            var tag = ( ( DialogOption<string?> ) language.SelectedItem! ).Value;
            rules.Children.Clear();
            rules.Children.Add( StudioControls.Text( UiText.BuiltInOcrProvider ) );
            Add( ProofingRuleKind.OcrLineWrap, UiText.PossibleOcrLineWrap );
            Add( ProofingRuleKind.OcrLookalike, UiText.PossibleOcrLookalike );
            Add( ProofingRuleKind.OcrRepetition, UiText.PossibleOcrRepetition );
            rules.Children.Add( StudioControls.Text( UiText.TypographyGroup ) );
            Add( ProofingRuleKind.PresentationLigature, UiText.ProofingLigatureRule );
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
