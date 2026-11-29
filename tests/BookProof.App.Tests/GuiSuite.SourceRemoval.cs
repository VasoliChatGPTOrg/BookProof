internal sealed partial class GuiSuite
{
    private void SourceRemovalChecks()
    {
        Test( "Remove scanned PDF detaches the scan with its calibration, leaves three-way and keeps both books and the PDF file",
            () =>
        {
            var studio = OpenRomanBooks();
            AnchorRomanPdfPage( studio );
            var ( original, revision ) = SnapshotBooks( studio );
            var file = SampleBytes( "source.pdf" );
            string? asked = null;
            studio.Answers.RemoveSource = source =>
            {
                asked = source;
                return Task.FromResult( ConfirmationChoice.Cancel );
            };
            Execute( studio, "remove-pdf-source" );
            Check( asked == "source.pdf" && !studio.Session.Project.PdfContent.IsDefault && studio.State.ThreeWay, "Cancelling removed the scan" );

            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Discard );
            Execute( studio, "remove-pdf-source" );
            Check( studio.Session.Project.PdfContent.IsDefault && !studio.State.ThreeWay && studio.Session.Project.PageMapping.Anchors.Count == 0
                && studio.GlobalStatus.Text == UiText.PdfSourceRemoved && BooksPreserved( studio, original, revision ) && SampleBytes( "source.pdf" ).SequenceEqual( file ),
                "Removing the scan did not detach it alone: " + studio.GlobalStatus.Text );
            Check( studio.SearchCommandsFor( "remove-pdf-source" ).Single( match => match.Id == "remove-pdf-source" ).DisabledReason is not null, "Remove stayed available without a scan" );

            ReopenProject( studio, "without-pdf.bookproof" );
            Check( studio.Session.Project.PdfContent.IsDefault && studio.Session.Project.Before is not null && studio.Session.Project.After is not null, "The reopened project brought the scan back or lost a book" );
            studio.CloseTestSession();
        } );
    }
}
