namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Previews which citation associations an unlink removes in the chosen scope and confirms it. The citation text, bibliography and
/// library records stay; only the links go.
/// </summary>
internal sealed class UnlinkCitationsDialog : StudioDialog
{
    /// <summary>Citation texts listed in the preview before the rest are counted only.</summary>
    private const int PreviewedCitations = 8;

    internal UnlinkCitationsDialog( IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
    {
        Title = UiText.RibbonUnlinkCitations;
        Classes.Add( StudioClasses.PresentationDialog );
        DialogOption<CitationUnlinkScope>[] options = [ .. scopes.Keys.Order().Select( scope => new DialogOption<CitationUnlinkScope>( scope, ScopeLabel( scope ) ) ) ];
        var scope = ChoiceField( "UnlinkCitationsScope", options, initial, ReferenceUiText.UnlinkCitationsScope );
        var summary = WrappedText( "" );
        var listed = WrappedText( "" );
        var unlink = Register( "UnlinkCitationsApply", PrimaryButton( ReferenceUiText.UnlinkCitations, () => Selected() ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.UnlinkCitationsKeepsText ) ], unlink, FormFields( scope, summary, listed ) );
        scope.SelectionChanged += ( _, _ ) => Update();
        Update();
        return;

        CitationUnlinkScope Selected() => ( ( DialogOption<CitationUnlinkScope> ) scope.SelectedItem! ).Value;

        void Update()
        {
            var occurrences = scopes[ Selected() ];
            unlink.IsEnabled = !occurrences.IsEmpty;
            summary.Text = UiText.Format( ReferenceUiText.UnlinkCitationsSummary, occurrences.Length );
            listed.Text = string.Join( Environment.NewLine, occurrences.Take( PreviewedCitations ).Select( occurrence => UiText.Format( UiText.TwoPartDetail, occurrence.Anchor.Text, occurrence.Anchor.Path ) ) );
        }
    }

    private static string ScopeLabel( CitationUnlinkScope scope ) => scope switch
    {
        CitationUnlinkScope.Selection => ReferenceUiText.UnlinkCitationsSelection,
        CitationUnlinkScope.Document => ReferenceUiText.UnlinkCitationsDocument,
        _ => ReferenceUiText.UnlinkCitationsBook
    };
}
