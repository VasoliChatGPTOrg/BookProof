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

        Test( "Remove original source detaches the original and its decisions, switches to editing the revision and keeps the revision and files",
            () =>
        {
            var ( studio, _, first ) = OpenFirstOfTwoChanges();
            Execute( studio, "reviewed" );
            var revision = Snapshot( studio.Session.Project.After! );
            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Cancel );
            Execute( studio, "remove-original-source" );
            Check( studio.Session.Project.Before is not null && studio.Session.Project.Reviewed.Contains( first.Fingerprint ), "Cancelling removed the original" );

            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Discard );
            Execute( studio, "remove-original-source" );
            Check( studio.Session.Project.Before is null && studio.State.Mode == WorkMode.Edit && studio.State.ActiveSide == BookSide.Revision
                && studio.Session.Project.Reviewed.Count == 0 && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts
                && studio.GlobalStatus.Text == UiText.Format( UiText.BookSourceRemoved, UiText.Original ),
                "Removing the original did not leave a valid revision workspace: " + studio.GlobalStatus.Text );
            Check( studio.SearchCommandsFor( "remove-original-source" ).Single( match => match.Id == "remove-original-source" ).DisabledReason == UiText.NoBookSelected, "Remove stayed available without an original" );

            ReopenProject( studio, "without-original.bookproof" );
            Check( studio.Session.Project.Before is null && studio.Session.Project.After is not null && Preserved( studio.Session.Project.After!, revision ), "The reopened project brought the original back or changed the revision" );
            studio.CloseTestSession();
        } );
    }
}
