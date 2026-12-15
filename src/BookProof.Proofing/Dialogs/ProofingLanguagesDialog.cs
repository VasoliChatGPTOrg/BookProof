namespace Vipl.BookProof.Proofing;

public sealed class ProofingLanguagesDialog : DialogView
{
    public ProofingLanguagesDialog( string[] languages, IReadOnlyList<string> disabled, IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = ProofingText.RibbonManageLanguages;
        Classes.Add( StudioClasses.PresentationDialog );
        var rows = languages.Select( language => new CheckBox
        {
            Tag = language,
            Content = ControlsText.Format( ProofingText.ProofingLanguageDictionaryCounts, language, Count( project, language ), Count( personal, language ) ),
            IsChecked = !disabled.Contains( language, StringComparer.OrdinalIgnoreCase )
        } ).ToArray();
        var fields = new ItemsControl
        {
            ItemsSource = rows
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ProofingText.ProofingLanguagesHelp ) ],
            Forms.PrimaryButton( ControlsText.Apply, () => rows.Where( row => row.IsChecked != true ).Select( row => ( string ) row.Tag! ).ToArray() ),
            fields );
    }

    private static int Count( IReadOnlyList<ProofingTerm> terms, string language ) =>
        terms.Count( term => term.Language.Equals( language, StringComparison.OrdinalIgnoreCase ) );
}
