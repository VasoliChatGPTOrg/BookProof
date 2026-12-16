namespace Vipl.BookProof.App.Tests;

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
        } );

        // #318 (58d0b0f2), #646 and #648. The same path and session may now hold another scan.
        Test( "A late PDF response cannot remove a same-name replacement in the same project",
            () =>
        {
            var studio = OpenRomanBooks();
            AnchorRomanPdfPage( studio );
            var project = studio.Session.Project;
            var first = project.PdfContent;
            var replacement = first;
            studio.Answers.RemoveSource = async name =>
            {
                await studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), name );
                replacement = project.PdfContent;
                return ConfirmationChoice.Discard;
            };
            Execute( studio, "remove-pdf-source" );
            Check( replacement != first && !replacement.IsDefault );
            Check( project.PdfContent == replacement && project.PdfName == "source.pdf" );
            Check( studio.State.ThreeWay && studio.LivePdfCount > 0 );
            Check( RemovalUnavailable( studio, "remove-pdf-source" ) is null );
        } );

        // #646 and #648. A new load of the same file starts a new annotation context even at the same page.
        Test( "A late PDF response cannot annotate a reloaded scan with the same hash and page",
            () =>
        {
            var studio = OpenRomanBooks();
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
            Execute( studio, "three-way" );
            var project = studio.Session.Project;
            var first = project.PdfContent;
            var page = project.PdfPage;
            studio.DialogAnswers.PdfRegion = async region =>
            {
                await studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" );
                return region;
            };
            Execute( studio, "pdf-reference-region" );
            Check( first != project.PdfContent && page == project.PdfPage );
            Check( project.PdfRegions.Count == 0 && project.PdfVerifications.Count == 0 );
            Check( studio.GlobalStatus.Text == PdfEvidenceText.ThePDFChangedOrTheRectangleIsInvalidSelect );
        } );

        // #316 and #651. Removing Original preserves the revision, its file and the remaining edit workspace.
        Test( "Remove original source detaches the original and its decisions, switches to editing the revision and keeps the revision and files",
            () =>
        {
            var ( studio, first ) = OpenReviewedChange();
            var revision = Snapshot( studio.Session.Project.After! );
            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Cancel );
            Execute( studio, "remove-original-source" );
            Check( studio.Session.Project.Before is not null && studio.Session.Project.Reviewed.Contains( first.Fingerprint ), "Cancelling removed the original" );

            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Discard );
            Execute( studio, "remove-original-source" );
            Check( studio.Session.Project.Before is null && studio.State is { Mode: WorkMode.Edit, ActiveSide: BookSide.Revision }
                                                         && studio.Session.Project.Reviewed.Count == 0 && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts
                                                         && studio.GlobalStatus.Text == UiText.Format( ShellText.BookSourceRemoved, ControlsText.Original ),
                "Removing the original did not leave a valid revision workspace: " + studio.GlobalStatus.Text );
            Check( RemovalUnavailable( studio, "remove-original-source" ) == ControlsText.NoBookSelected, "Remove stayed available without an original" );

            ReopenedWithout( studio, BookSide.Original, revision );
        } );

        // #317 and #651. Only confirmation may discard the named revision drafts, and the original stays intact.
        Test( "Remove current EPUB source confirms its pending drafts, keeps them on cancel and leaves the original with its file",
            () =>
        {
            var ( studio, first ) = OpenReviewedChange();
            var original = Snapshot( studio.Session.Project.Before! );
            var draft = studio.Session.Open( BookSide.Revision, studio.Session.Project.After!.Documents[ 0 ].Path );
            studio.Session.UpdateDraft( draft, draft.Draft + "<!-- pending -->" );
            var edited = draft.Draft;
            string? consequence = null;
            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Cancel );
            studio.Answers.RemoveSourceConsequence = text => consequence = text;
            Check( RemovalUnavailable( studio, "remove-revision-source" ) is null, "Pending drafts blocked removing the revision" );
            Execute( studio, "remove-revision-source" );
            Check( studio.Session.Project.After is not null && draft.Draft == edited && draft.Modified && studio.Session.Project.Reviewed.Contains( first.Fingerprint )
                && consequence!.Contains( UiText.Format( ShellText.RemoveRevisionDiscardsDrafts, 1 ) ),
                "Cancelling changed the revision, its draft or decisions: " + consequence );

            studio.Answers.RemoveSource = _ => Task.FromResult( ConfirmationChoice.Discard );
            Execute( studio, "remove-revision-source" );
            Check( studio.Session.Project.After is null && studio.State is { Mode: WorkMode.Compare, ActiveSide: BookSide.Original }
                                                        && studio.Session.Project.Reviewed.Count == 0 && !studio.Session.HasDrafts && !studio.State.ThreeWay && Preserved( studio.Session.Project.Before!, original )
                                                        && studio.GlobalStatus.Text == UiText.Format( ShellText.BookSourceRemoved, ControlsText.Revision ),
                "Removing the revision did not leave a valid original workspace: " + studio.GlobalStatus.Text );
            Check( RemovalUnavailable( studio, "remove-revision-source" ) == ControlsText.NoBookSelected, "Remove stayed available without a revision" );

            ReopenedWithout( studio, BookSide.Revision, original );
        } );
    }

    private ( StudioWindow Studio, TextChange First ) OpenReviewedChange()
    {
        var ( studio, _, first ) = OpenFirstOfTwoChanges();
        Execute( studio, "reviewed" );
        return ( studio, first );
    }

    private static string? RemovalUnavailable( StudioWindow studio, string id ) => studio.SearchCommandsFor( id ).Single( match => match.Id == id ).DisabledReason;

    /// <summary>Reopens the saved project and checks that the removed side stays absent and the kept book unchanged.</summary>
    private void ReopenedWithout( StudioWindow studio, BookSide removed, Dictionary<string, byte[]> kept )
    {
        var remaining = removed == BookSide.Original ? BookSide.Revision : BookSide.Original;
        ReopenProject( studio, "without-" + removed.ToString().ToLowerInvariant() + ".bookproof" );
        Check( studio.Session.BookFor( removed ) is null && studio.Session.BookFor( remaining ) is { } book && Preserved( book, kept ),
            "The reopened project brought the " + removed + " back or changed the other book" );
        studio.CloseTestSession();
    }
}
