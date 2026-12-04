namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Edits the records one linked citation cites: their order, additions and removals, and each record's locator, prefix, suffix and
/// suppress-author flag. The citation keeps its identity and anchor; its text in the book is shown read-only.
/// </summary>
internal sealed class CitationEditDialog : CitationDialog
{
    internal CitationEditDialog( CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records )
    {
        Title = UiText.RibbonEditCitation;
        Classes.Add( "studio-presentation-dialog" );
        List<CitationItem> items = [ .. occurrence.Items ];
        var save = Register( "CitationEditSave", PrimaryButton( UiText.Save, () => items.ToArray() ) );
        var editor = ClusterEditor( "CitationEdit", items, records, () => save.IsEnabled = CompleteCluster( items ) );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.CitationLinkSelectedText, occurrence.Anchor.Text, occurrence.Anchor.Path ) ) ],
            save,
            FormFields( editor ) );
    }
}
