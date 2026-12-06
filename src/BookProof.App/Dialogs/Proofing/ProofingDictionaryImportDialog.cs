namespace Vipl.BookProof.App.Dialogs.Proofing;

internal enum ProofingDictionaryScope
{
    Project, Personal
}

internal sealed class ProofingDictionaryImportDialog : StudioDialog
{
    internal ProofingDictionaryImportDialog( ProofingDictionaryImport import, IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = UiText.RibbonImport;
        Classes.Add( "studio-presentation-dialog" );
        var destination = ChoiceField( "DictionaryImportDestination", [ new( ProofingDictionaryScope.Project, UiText.RibbonProjectDictionary ),
            new( ProofingDictionaryScope.Personal, UiText.RibbonPersonalDictionary ) ], ProofingDictionaryScope.Project, UiText.ProofingDictionaryScope );
        var duplicate = StudioControls.WrappedText( "" );
        var apply = PrimaryButton( UiText.RibbonImport, () => Scope() );
        destination.SelectionChanged += ( _, _ ) => Update();
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.ProofingDictionaryImportSummary,
            import.Language, import.Encoding, import.InputCount ) ) ],
            apply,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { destination, duplicate }
            } );
        Update();
        return;

        ProofingDictionaryScope Scope() => ( ( DialogOption<ProofingDictionaryScope> ) destination.SelectedItem! ).Value;

        void Update()
        {
            var existing = ( Scope() == ProofingDictionaryScope.Project ? project : personal )
                .Where( term => term.Language.Equals( import.Language, StringComparison.OrdinalIgnoreCase ) )
                .Select( term => term.Text )
                .ToHashSet( StringComparer.OrdinalIgnoreCase );
            var matching = import.Terms.Count( term => existing.Contains( term.Text ) );
            duplicate.Text = UiText.Format( UiText.ProofingDictionaryImportDuplicates, import.Duplicates, matching, import.Terms.Length - matching );
            apply.IsEnabled = import.Terms.Length > matching;
        }
    }
}
