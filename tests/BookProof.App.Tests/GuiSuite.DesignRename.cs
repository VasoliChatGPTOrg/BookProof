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

        Test( "Export and import book design write a portable file without changing the book and import a colliding name only after confirmation",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            var revision = Snapshot( studio.Session.Project.After! );
            var path = Path.Combine( temp, "exported.bpdesign" );
            string? offered = null;
            studio.Files.SavePath = ( name, pattern ) =>
            {
                offered = pattern;
                return Task.FromResult<string?>( path );
            };
            Execute( studio, "export-book-design" );
            var ( design, palette ) = BookDesignFile.Parse( File.ReadAllText( path ) );
            Check( offered == "*.bpdesign" && design.Name == BookThemes.DisplayName( BookThemes.Presets[ 0 ] ) && palette is null && Preserved( studio.Session.Project.After!, revision ),
                "The exported design was wrong or the book changed: " + studio.GlobalStatus.Text );

            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( path );
            BookDesignImport? previewed = null;
            studio.DialogAnswers.ImportBookDesign = import =>
            {
                previewed = import;
                return Task.FromResult( false );
            };
            Execute( studio, "import-book-design" );
            Check( previewed is { CollidedName: not null } && Preserved( studio.Session.Project.After!, revision ), "Cancelling the import changed the book or no collision was shown" );
            studio.DialogAnswers.ImportBookDesign = _ => Task.FromResult( true );
            Execute( studio, "import-book-design" );
            Check( BookThemes.Catalog( studio.Session.Project.After! ).Any( theme => theme.Name == previewed!.Design.Name && !BookThemes.IsPreset( theme ) )
                && studio.GlobalStatus.Text == UiText.Format( UiText.BookDesignImported, previewed!.Design.Name ),
                "The confirmed import was not saved: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        Test( "Book colors apply a chosen palette as the book's own stylesheet, cancel without edits and undo",
            () =>
        {
            var ( studio, package, original ) = OpenContentsPackage();
            IReadOnlyList<ViewChoice<string>>? offered = null;
            studio.DialogAnswers.BookPalette = palettes =>
            {
                offered = palettes;
                return Task.FromResult<string?>( null );
            };
            Execute( studio, "book-colors" );
            Check( offered is { Count: > 1 } && BookPalette.Read( studio.Session.Project.After! ) is null, "Cancelling applied a palette or none was offered" );

            Execute( studio, "book-colors:" + offered![ 1 ].Value );
            Check( BookPalette.Read( studio.Session.Project.After! ) is { } palette && palette.Name == offered[ 1 ].Caption
                && studio.GlobalStatus.Text == UiText.Format( UiText.BookColorsApplied, offered[ 1 ].Caption ),
                "The palette was not applied: " + studio.GlobalStatus.Text );
            Execute( studio, "use-design-colors" );
            Check( BookPalette.Read( studio.Session.Project.After! ) is null && studio.GlobalStatus.Text == UiText.BookUsesDesignColors, "Design colors did not replace the palette" );
            Execute( studio, "undo" );
            Check( BookPalette.Read( studio.Session.Project.After! ) is not null, "Undo did not restore the palette" );
            UndoRestoresPackage( studio, package, original, 1 );
        } );
    }
}
