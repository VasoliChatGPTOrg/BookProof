namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>
/// Shows the bibliography of the book's cited records in the project style before it is inserted, with the processor's findings,
/// and asks for its heading, which starts as the project's saved heading (#392); <c>intro</c> says where it goes. Nothing changes
/// until the dialog is confirmed; confirming returns only the heading.
/// </summary>
internal sealed class BibliographyDialog : StudioDialog
{
    /// <summary>The entries the preview lists before the rest are counted only.</summary>
    private const int PreviewedEntries = 12;

    internal BibliographyDialog( GeneratedBibliography preview, string intro, int citations )
    {
        Title = UiText.RibbonBibliography;
        Classes.Add( StudioClasses.PresentationDialog );
        var heading = TextField( "BibliographyHeading", preview.Heading, ReferenceUiText.BibliographyHeading );
        var summary = UiText.Format( ReferenceUiText.BibliographySummary, preview.Entries.Length, citations );
        if ( preview.Unresolved > 0 )
        {
            summary += Environment.NewLine + UiText.Format( ReferenceUiText.CitationsLeftOut, preview.Unresolved );
        }
        List<string> entries = [ .. preview.Entries.Take( PreviewedEntries ).Select( entry => entry.Text ) ];
        if ( preview.Entries.Length > PreviewedEntries )
        {
            entries.Add( UiText.Format( ReferenceUiText.BibliographyMoreEntries, preview.Entries.Length - PreviewedEntries ) );
        }
        var insert = Register( "BibliographyInsert", PrimaryButton( ReferenceUiText.BibliographyInsert,
            () => BibliographySettings.HeadingProblem( heading.Text ) is null ? heading.Text?.Trim() : null ) );
        var summaryText = Register( "BibliographySummary", WrappedText( summary ) );

        var headingLabel = new TextBlock
        {
            Text = ReferenceUiText.BibliographyHeading
        };
        var entriesTitle = new TextBlock
        {
            Text = ReferenceUiText.BibliographyEntries,
            Classes = { StudioClasses.DialogTitle }
        };
        var fields = FormFields( headingLabel,
            heading,
            summaryText,
            entriesTitle,
            Register( "BibliographyEntries", WrappedText( string.Join( Environment.NewLine, entries ) ) ),
            Register( "BibliographyFindings", WrappedText( CitationStyleDialog.FindingsText( preview.Findings ) ) ) );
        Content = ScrollingForm( [ DialogTitle( Title ), Register( "BibliographyIntro", WrappedText( intro ) ) ], insert, fields );
        heading.TextChanged += ( _, _ ) =>
        {
            var problem = BibliographySettings.HeadingProblem( heading.Text );
            insert.IsEnabled = problem is null;
            summaryText.Text = problem ?? summary;
        };
    }
}
