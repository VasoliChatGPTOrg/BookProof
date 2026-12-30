
namespace Vipl.BookProof.References;

/// <summary>
/// Previews which citation associations an unlink removes in the chosen scope and confirms it. The citation text, bibliography and
/// library records stay; only the links go.
/// </summary>
public sealed class UnlinkCitationsDialog : DialogView
{
    /// <summary>Citation texts listed in the preview before the rest are counted only.</summary>
    private const int PreviewedCitations = 8;

    public UnlinkCitationsDialog( string title, IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>> scopes, CitationUnlinkScope initial )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        DialogOption<CitationUnlinkScope>[] options = [ .. scopes.Keys.Order().Select( scope => new DialogOption<CitationUnlinkScope>( scope, ScopeLabel( scope ) ) ) ];
        var scope = Forms.ChoiceField( "UnlinkCitationsScope", options, initial, ReferenceUiText.UnlinkCitationsScope );
        var summary = Announced( WrappedText( "" ) );
        var listed = WrappedText( "" );
        var unlink = Forms.Register( "UnlinkCitationsApply", Forms.PrimaryButton( ReferenceUiText.UnlinkCitations, () => Selected() ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.UnlinkCitationsKeepsText ) ], unlink, FormFields( scope, summary, listed ) );
        scope.SelectionChanged += ( _, _ ) => Update();
        Update();
        return;

        CitationUnlinkScope Selected() => ( ( DialogOption<CitationUnlinkScope> ) scope.SelectedItem! ).Value;

        void Update()
        {
            var occurrences = scopes[ Selected() ];
            unlink.IsEnabled = !occurrences.IsEmpty;
            summary.Text = ReferenceUiText.Format( ReferenceUiText.UnlinkCitationsSummary, occurrences.Length );
            listed.Text = string.Join( Environment.NewLine, occurrences.Take( PreviewedCitations ).Select( occurrence => ReferenceUiText.Format( ControlsText.TwoPartDetail, occurrence.Anchor.Text, occurrence.Anchor.Path ) ) );
        }
    }

    private static string ScopeLabel( CitationUnlinkScope scope ) => scope switch
    {
        CitationUnlinkScope.Selection => ReferenceUiText.UnlinkCitationsSelection,
        CitationUnlinkScope.Document => ReferenceUiText.UnlinkCitationsDocument,
        _ => ReferenceUiText.UnlinkCitationsBook
    };
}
