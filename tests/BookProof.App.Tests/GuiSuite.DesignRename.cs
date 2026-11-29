internal sealed partial class GuiSuite
{
    private void DesignRenameChecks()
    {
        Test( "Rename book design renames the selected saved design, refuses a built-in name and is unavailable for built-in designs",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            Check( studio.SearchCommandsFor( "rename-book-design" ).Single( match => match.Id == "rename-book-design" ).DisabledReason is not null, "A built-in design was offered for renaming" );
            studio.DialogAnswers.DesignDefinition = ( initial, _ ) => Task.FromResult<BookTheme?>( initial with
            {
                Name = "House style"
            } );
            Execute( studio, "new-book-design" );
            var saved = BookThemes.Catalog( studio.Session.Project.After! ).Single( theme => theme.Name == "House style" );

            string? Renamed( string name )
            {
                studio.DialogAnswers.RenameBookDesign = _ => Task.FromResult<string?>( name );
                Execute( studio, "rename-book-design" );
                return BookThemes.Catalog( studio.Session.Project.After! ).Single( theme => theme.Id == saved.Id ).Name;
            }

            Check( Renamed( "Press style" ) == "Press style" && studio.GlobalStatus.Text == UiText.Format( UiText.BookDesignRenamed, "Press style" ),
                "The saved design was not renamed: " + studio.GlobalStatus.Text );
            Check( Renamed( "Classic" ) == "Press style", "A built-in name was accepted" );
            studio.CloseTestSession();
        } );
    }
}
