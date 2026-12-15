namespace Vipl.BookProof.Proofing;

public enum ProofingDictionaryScope
{
    Project, Personal
}

/// <summary>The choice between the project and the personal dictionary, which the import and export dialogs share.</summary>
internal static class ProofingDictionaryScopes
{
    internal static ComboBox Field( DialogForms forms, string name ) => forms.ChoiceField( name,
        [ new( ProofingDictionaryScope.Project, ProofingText.RibbonProjectDictionary ), new( ProofingDictionaryScope.Personal, ProofingText.RibbonPersonalDictionary ) ],
        ProofingDictionaryScope.Project, ProofingText.ProofingDictionaryScope );

    internal static ProofingDictionaryScope Chosen( ComboBox field ) => ( ( DialogOption<ProofingDictionaryScope> ) field.SelectedItem! ).Value;
}

public sealed class ProofingDictionaryImportDialog : DialogView
{
    public ProofingDictionaryImportDialog( ProofingDictionaryImport import, IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = ControlsText.RibbonImport;
        Classes.Add( StudioClasses.PresentationDialog );
        var destination = ProofingDictionaryScopes.Field( Forms, "DictionaryImportDestination" );
        var duplicate = WrappedText( "" );
        var apply = Forms.PrimaryButton( ControlsText.RibbonImport, () => Scope() );
        destination.SelectionChanged += ( _, _ ) => Update();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ControlsText.Format( ProofingText.ProofingDictionaryImportSummary,
            import.Language, import.Encoding, import.InputCount ) ) ],
            apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { destination, duplicate }
            } );
        Update();
        return;

        ProofingDictionaryScope Scope() => ProofingDictionaryScopes.Chosen( destination );

        void Update()
        {
            var existing = ( Scope() == ProofingDictionaryScope.Project ? project : personal )
                .Where( term => term.Language.Equals( import.Language, StringComparison.OrdinalIgnoreCase ) )
                .Select( term => term.Text )
                .ToHashSet( StringComparer.OrdinalIgnoreCase );
            var matching = import.Terms.Count( term => existing.Contains( term.Text ) );
            duplicate.Text = ControlsText.Format( ProofingText.ProofingDictionaryImportDuplicates, import.Duplicates, matching, import.Terms.Length - matching );
            apply.IsEnabled = import.Terms.Length > matching;
        }
    }
}
