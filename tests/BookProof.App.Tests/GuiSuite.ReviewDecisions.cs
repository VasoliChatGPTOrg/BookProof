namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ReviewDecisionChecks()
    {
        Test( "Correction and Undo keep the reviewed filter tied to unchanged content identities",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            studio.DialogAnswers.ReviewBatch = _ => Task.FromResult( true );
            Execute( studio, "accept-visible" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var changes = list.Items.OfType<TextChange>().ToArray();
            Check( changes.Length == 2, "The fixture did not have two independent changes" );
            list.SelectedItem = changes[ 0 ];
            Dispatcher.UIThread.RunJobs();
            Find<TextBox>( studio, "StudioAfterChange" ).Text = "corrected wording";
            Execute( studio, "apply-next" );
            Check( studio.Session.Project.Reviewed.SetEquals( [ changes[ 1 ].Fingerprint ] ), "Correction discarded the other file's reviewed decision" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Check( list.Items.OfType<TextChange>().Single().Fingerprint == changes[ 1 ].Fingerprint, "The reviewed filter showed an obsolete or missing decision" );
            Execute( studio, "undo" );
            Check( list.ItemCount == 2 && studio.Session.Project.Reviewed.Count == 2, "Undo did not restore the reviewed queue" );
            Execute( studio, "redo" );
            Check( list.ItemCount == 1 && studio.Session.Project.Reviewed.Count == 1, "Redo restored an obsolete reviewed hunk" );
            studio.CloseTestSession();
        } );

        Test( "Invalid draft previews preserve committed decisions and Apply invalidates only the edited file",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            studio.DialogAnswers.ReviewBatch = _ => Task.FromResult( true );
            Execute( studio, "accept-visible" );
            var changes = Find<ListBox>( studio, "StudioChanges" ).Items.OfType<TextChange>().ToArray();
            var retained = changes.Single( change => change.AfterText.Contains( "twenty", StringComparison.Ordinal ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.Session.Project.Reviewed.Count == 2 && buffer.Error is not null, "An invalid preview changed committed decisions" );
            studio.Session.UpdateDraft( buffer, buffer.Baseline.Replace( "OCR mistake", "OCR corrected", StringComparison.Ordinal ) );
            Execute( studio, "apply-drafts" );
            Check( !buffer.Modified && studio.Session.Project.Reviewed.SetEquals( [ retained.Fingerprint ] ), "Apply did not preserve the untouched file's decision" );
            studio.CloseTestSession();
        } );

        Test( "Refreshing changed committed content prunes only obsolete review cards without writing Original",
            () =>
        {
            var ( original, revision ) = ReviewBooks();
            var studio = OpenComparison( original, revision );
            var originalBytes = Snapshot( original );
            studio.DialogAnswers.ReviewBatch = _ => Task.FromResult( true );
            Execute( studio, "accept-visible" );
            revision.FindDocument( "book.xhtml" )!.Edit( dom => dom.Body!.TextContent = "Newer committed text" );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.Session.Project.Reviewed.Count == 1 && studio.Session.Dirty, "Refresh retained stale decisions or cleared the other file" );
            Check( Preserved( original, originalBytes ), "Review reconciliation changed Original bytes" );
            studio.CloseTestSession();
        } );
    }
}
