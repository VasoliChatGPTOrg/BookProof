
namespace Vipl.BookProof.References;

/// <summary>
/// Edits the records one linked citation cites: their order, additions and removals, and each record's locator, prefix, suffix and
/// suppress-author flag. The citation keeps its identity and anchor; its text in the book is shown read-only.
/// </summary>
public sealed class CitationEditDialog : CitationDialog
{
    public CitationEditDialog( string title, CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
    {
        Title = title;
        Classes.Add( StudioClasses.PresentationDialog );
        List<CitationItem> items = [ .. occurrence.Items ];
        var save = Forms.Register( "CitationEditSave", Forms.PrimaryButton( ControlsText.Save, items.ToArray ) );
        var editor = ClusterEditor( "CitationEdit", items, records, () => save.IsEnabled = CompleteCluster( items ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ReferenceUiText.Format( ReferenceUiText.CitationLinkSelectedText, occurrence.Anchor.Text, occurrence.Anchor.Path ) ) ],
            save,
            FormFields( editor ) );
    }
}
