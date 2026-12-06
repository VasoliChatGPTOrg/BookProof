namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed record ProofingDictionaryExportChoice( ProofingDictionaryScope Scope, string Language );

internal sealed class ProofingDictionaryExportDialog : StudioDialog
{
    internal ProofingDictionaryExportDialog( IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = UiText.RibbonExport;
        Classes.Add( "studio-presentation-dialog" );
        var scope = ChoiceField( "DictionaryExportScope", [ new( ProofingDictionaryScope.Project, UiText.RibbonProjectDictionary ),
            new( ProofingDictionaryScope.Personal, UiText.RibbonPersonalDictionary ) ], ProofingDictionaryScope.Project, UiText.ProofingDictionaryScope );
        var languages = Register( "DictionaryExportLanguage", new ComboBox(), UiText.Language );
        var summary = StudioControls.WrappedText( "" );
        var export = PrimaryButton( UiText.RibbonExport, () => languages.SelectedItem is string tag ? new ProofingDictionaryExportChoice( Scope(), tag ) : null );
        scope.SelectionChanged += ( _, _ ) => ShowLanguages();
        languages.SelectionChanged += ( _, _ ) => ShowCount();
        Content = ScrollingForm( [ DialogTitle( Title ) ],
            export,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children =
                {
                    StudioControls.Text( UiText.ProofingDictionaryScope ), scope, StudioControls.Text( UiText.Language ), languages, summary
                }
            } );
        ShowLanguages();
        return;

        ProofingDictionaryScope Scope() => ( ( DialogOption<ProofingDictionaryScope> ) scope.SelectedItem! ).Value;

        IReadOnlyList<ProofingTerm> Entries() => Scope() == ProofingDictionaryScope.Project ? project : personal;

        void ShowLanguages()
        {
            var tags = Entries().Select( item => item.Language ).Distinct( StringComparer.OrdinalIgnoreCase ).Order( StringComparer.Ordinal ).ToArray();
            languages.ItemsSource = tags;
            languages.SelectedIndex = tags.Length == 0 ? - 1 : 0;
            ShowCount();
        }

        void ShowCount()
        {
            var tag = languages.SelectedItem as string;
            export.IsEnabled = tag is not null;
            summary.Text = tag is null ? UiText.ProofingDictionaryExportEmpty
                : UiText.Format( UiText.ProofingDictionaryExportCount, Entries().Count( item => string.Equals( item.Language, tag, StringComparison.OrdinalIgnoreCase ) ) );
        }
    }
}
