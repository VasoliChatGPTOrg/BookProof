namespace Vipl.BookProof.Proofing;

public sealed record ProofingDictionaryExportChoice( ProofingDictionaryScope Scope, string Language );

public sealed class ProofingDictionaryExportDialog : DialogView
{
    public ProofingDictionaryExportDialog( IReadOnlyList<ProofingTerm> project, IReadOnlyList<ProofingTerm> personal )
    {
        Title = ControlsText.RibbonExport;
        Classes.Add( StudioClasses.PresentationDialog );
        var scope = ProofingDictionaryScopes.Field( Forms, "DictionaryExportScope" );
        var languages = Forms.Register( "DictionaryExportLanguage", new ComboBox(), ControlsText.Language );
        var summary = Announced( WrappedText( "" ) );
        var export = Forms.PrimaryButton( ControlsText.RibbonExport, () => languages.SelectedItem is string tag ? new ProofingDictionaryExportChoice( Scope(), tag ) : null );
        scope.SelectionChanged += ( _, _ ) => ShowLanguages();
        languages.SelectionChanged += ( _, _ ) => ShowCount();
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ],
            export,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( ProofingText.ProofingDictionaryScope ), scope, Text( ControlsText.Language ), languages, summary
                }
            } );
        ShowLanguages();
        return;

        ProofingDictionaryScope Scope() => ProofingDictionaryScopes.Chosen( scope );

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
            summary.Text = tag is null ? ProofingText.ProofingDictionaryExportEmpty
                : ControlsText.Format( ProofingText.ProofingDictionaryExportCount, Entries().Count( item => string.Equals( item.Language, tag, StringComparison.OrdinalIgnoreCase ) ) );
        }
    }
}
