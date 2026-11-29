internal sealed partial class GuiSuite
{
    private void DiffGranularityChecks()
    {
        Test( "Text granularity switches the comparison to grapheme changes, keeps stable decisions and the books, and survives reopening",
            () =>
        {
            var studio = OpenTwoChangeComparison();
            var list = Find<ListBox>( studio, "StudioChanges" );
            var words = list.Items.OfType<TextChange>().ToArray();
            var stable = words.Single( change => change.BeforeText == "20" );
            var split = words.Single( change => change.BeforeText == "error" );
            foreach ( var change in words )
            {
                studio.Session.MarkReviewed( change, true );
            }

            var ( original, revision ) = SnapshotBooks( studio );
            Execute( studio, "diff-granularity" );
            var characters = list.Items.OfType<TextChange>().ToArray();
            Check( studio.Session.Project.Options.Granularity == DiffGranularity.Character && characters.Length > words.Length
                && characters.Any( change => change.Fingerprint == stable.Fingerprint ) && characters.All( change => change.BeforeText != "error" ),
                "Character granularity did not refine the changed word: " + string.Join( " | ", characters.Select( change => change.BeforeText + "→" + change.AfterText ) ) );
            Check( studio.Session.Project.Reviewed.SetEquals( [ stable.Fingerprint ] ) && BooksPreserved( studio, original, revision ) && !studio.Session.HasDrafts
                && studio.GlobalStatus.Text == UiText.Format( UiText.DiffGranularityChanged, UiText.DiffGranularityCharacters ),
                "Changing granularity did not keep only stable decisions and both books: " + studio.GlobalStatus.Text );

            ReopenProject( studio, "characters.bookproof" );
            Check( studio.Session.Project.Options.Granularity == DiffGranularity.Character && list.Items.OfType<TextChange>().Count() == characters.Length, "Reopening lost the text granularity" );
            Execute( studio, "diff-granularity" );
            Check( studio.Session.Project.Options.Granularity == DiffGranularity.Word && list.Items.OfType<TextChange>().Select( change => change.Fingerprint ).SequenceEqual( words.Select( change => change.Fingerprint ) )
                && studio.Session.Project.Reviewed.Contains( stable.Fingerprint ) && !studio.Session.Project.Reviewed.Contains( split.Fingerprint ),
                "Word granularity did not restore the original change identities" );
            studio.CloseTestSession();
        } );

        Test( "Text granularity is unavailable without a comparison and leaves the default option",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Check( studio.SearchCommandsFor( "diff-granularity" ).Single( match => match.Id == "diff-granularity" ).DisabledReason is not null, "Granularity was offered without an original" );
            Execute( studio, "diff-granularity" );
            Check( studio.Session.Project.Options.Granularity == DiffGranularity.Word, "An unavailable granularity command changed the option" );
            studio.CloseTestSession();
        } );
    }
}
