namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingLanguagesDialog : StudioDialog
{
    internal ProofingLanguagesDialog( string[] languages, IReadOnlyList<string> disabled, IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = UiText.RibbonManageLanguages;
        Classes.Add( "studio-presentation-dialog" );
        var rows = languages.Select( language => new CheckBox
        {
            Tag = language,
            Content = UiText.Format( UiText.ProofingLanguageDictionaryCounts, language, Count( project, language ), Count( personal, language ) ),
            IsChecked = !disabled.Contains( language, StringComparer.OrdinalIgnoreCase )
        } ).ToArray();
        var fields = new ItemsControl
        {
            ItemsSource = rows
        };
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ProofingLanguagesHelp ) ],
            PrimaryButton( UiText.Apply, () => rows.Where( row => row.IsChecked != true ).Select( row => ( string ) row.Tag! ).ToArray() ),
            fields );
    }

    private static int Count( IReadOnlyList<ProofingTerm> terms, string language ) =>
        terms.Count( term => term.Language.Equals( language, StringComparison.OrdinalIgnoreCase ) );
}
