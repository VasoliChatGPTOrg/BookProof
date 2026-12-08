namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void SelectedBatchChecks()
    {
        // Issue #323 (selected-changes batch): the preview holds exactly the selected visible identities, a changed selection
        // cancels the batch and one Undo removes it. Issue #622 (TD-76): the changed selection starts debounced change
        // navigation, which reports its own status; the dialog answer waits for it as a real modal dialog stays open past it.
        Test( "Review selected changes previews exactly the selected visible identities across files, cancels when the selection changes and undoes as one decision",
            () =>
        {
            var studio = OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ),
                ( "second.xhtml", "Paragraph 30:", "Paragraph thirty:" ) );
            var list = Find<ListBox>( studio, "StudioChanges" );
            var all = list.Items.OfType<TextChange>().ToArray();
            Check( all.Length == 3, "The fixture did not produce three changes" );
            var ( books, revision ) = SnapshotBooks( studio );
            list.SelectedItems!.Clear();
            Dispatcher.UIThread.RunJobs();
            Check( studio.SearchCommandsFor( "batch-selected" ).Single( match => match.Id == "batch-selected" ).DisabledReason == UiText.ReviewBatchSelectChanges, "Batch was offered without a selection" );

            TextChange[] chosen = [ all[ 0 ], all[ 2 ] ];
            foreach ( var change in chosen )
            {
                list.SelectedItems.Add( change );
            }

            Dispatcher.UIThread.RunJobs();
            studio.DialogAnswers.ReviewBatch = async request =>
            {
                Check( request.Preview.Scope == ReviewBatchScope.SelectedChanges
                    && request.Preview.Targets.Select( target => target.Change.Fingerprint ).SequenceEqual( chosen.Select( change => change.Fingerprint ) )
                    && request.Preview.Files.Length == 2 && request.Preview.ExcludedChanges == 1,
                    "The preview did not hold exactly the selected identities" );
                list.SelectedItems.Remove( chosen[ 1 ] );
                await studio.SelectedChangeTask;
                return true;
            };
            Execute( studio, "batch-selected" );
            Check( studio.Session.Project.Reviewed.Count == 0 && !studio.Session.CanUndo && studio.GlobalStatus.Text == UiText.ReviewBatchChanged, "A changed selection still recorded the batch" );

            list.SelectedItems.Add( chosen[ 1 ] );
            Dispatcher.UIThread.RunJobs();
            studio.DialogAnswers.ReviewBatch = _ => Task.FromResult( true );
            Execute( studio, "batch-selected" );
            Check( studio.Session.Project.Reviewed.SetEquals( chosen.Select( change => change.Fingerprint ) ) && BooksPreserved( studio, books, revision ),
                "The batch did not accept only the selected changes: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( studio.Session.Project.Reviewed.Count == 0, "One Undo did not remove the selected batch" );

            Find<TextBox>( studio, "StudioChangeSearch" ).Text = "second.xhtml";
            Dispatcher.UIThread.RunJobs();
            foreach ( var change in list.Items.OfType<TextChange>() )
            {
                list.SelectedItems.Add( change );
            }

            Dispatcher.UIThread.RunJobs();
            studio.DialogAnswers.ReviewBatch = request =>
            {
                Check( request.Preview.Targets.All( target => target.File?.Path == "second.xhtml" ) && request.Preview.Targets.Length == 2, "A hidden change joined the selected batch" );
                return Task.FromResult( false );
            };
            Execute( studio, "batch-selected" );
            Check( studio.Session.Project.Reviewed.Count == 0, "Cancelling recorded decisions" );
        } );
    }
}
