internal sealed partial class GuiSuite
{
    /// <summary>Two navigation books open in Compare, the revision changed by replacing text in the named documents.</summary>
    private StudioWindow OpenNavigationComparison( params ( string Path, string Find, string Replace )[] edits )
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
        var revised = Task.Run( async () =>
        {
            var book = NavigationBook();
            foreach ( var ( path, find, replace ) in edits )
            {
                await book.ReplaceDocumentSourceAsync( path, book.GetDocumentSource( path ).Replace( find, replace ) );
            }

            return book;
        } ).GetAwaiter().GetResult();
        Pump( studio.LoadBookAsync( BookSide.Revision, revised ) );
        return studio;
    }

    /// <summary>Two navigation books whose revision changes one word in each chapter, open in Compare.</summary>
    private StudioWindow OpenTwoChangeComparison() => OpenNavigationComparison( ( "book.xhtml", "OCR error", "OCR mistake" ), ( "second.xhtml", "Paragraph 20:", "Paragraph twenty:" ) );

    /// <summary>Whether both books still have the snapshot bytes and no draft is pending.</summary>
    private static bool BooksPreserved( StudioWindow studio, Dictionary<string, byte[]> original, Dictionary<string, byte[]> revision ) =>
        Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.HasDrafts;

    /// <summary>Saves the project under the test folder and opens it again in the same window.</summary>
    private void ReopenProject( StudioWindow studio, string name )
    {
        var path = Path.Combine( temp, name );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
    }

    private void SkippedChangeChecks()
    {
        Test( "Skip change records a distinct skipped state, advances in the queue, keeps the books and survives reopening the project",
            () =>
        {
            var studio = OpenTwoChangeComparison();
            var list = Find<ListBox>( studio, "StudioChanges" );
            var original = Snapshot( studio.Session.Project.Before! );
            var revision = Snapshot( studio.Session.Project.After! );
            list.SelectedIndex = - 1;
            Execute( studio, "next" );
            var first = ( TextChange ) list.SelectedItem!;
            Execute( studio, "skip-change" );
            Check( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ) && !studio.Session.Project.Reviewed.Contains( first.Fingerprint )
                && ( ( TextChange ) list.SelectedItem! ).Fingerprint != first.Fingerprint && studio.GlobalStatus.Text == UiText.Format( UiText.ChangeSkipped, first.Number ),
                "Skipping did not record the state or advance: " + studio.GlobalStatus.Text );
            Check( BooksPreserved( studio, original, revision ), "Skipping changed a book" );

            ReopenProject( studio, "skipped.bookproof" );
            Check( studio.State.SkippedChanges.SequenceEqual( [ first.Fingerprint ] ), "The skipped state did not survive reopening the project" );

            list = Find<ListBox>( studio, "StudioChanges" );
            list.SelectedItem = list.Items.OfType<TextChange>().Single( change => change.Fingerprint == first.Fingerprint );
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "reviewed" );
            Check( studio.State.SkippedChanges.Count == 0 && studio.Session.Project.Reviewed.Contains( first.Fingerprint ), "Reviewing a skipped change did not replace its skipped state" );
            studio.CloseTestSession();
        } );
    }
}
