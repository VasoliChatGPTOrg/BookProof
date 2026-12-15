using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The palettes Book colors offers, closing its chooser without applying one.</summary>
    private static IReadOnlyList<ViewChoice<string>> OfferedPalettes( StudioWindow studio )
    {
        IReadOnlyList<ViewChoice<string>> offered = [];
        studio.DialogAnswers.BookPalette = Cancelled<IReadOnlyList<ViewChoice<string>>, string?>( palettes => offered = palettes );
        Execute( studio, "book-colors" );
        return offered;
    }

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

            Check( Renamed( "Press style" ) == "Press style" && studio.GlobalStatus.Text == UiText.Format( FormattingText.BookDesignRenamed, "Press style" ),
                "The saved design was not renamed: " + studio.GlobalStatus.Text );
            Check( Renamed( "Classic" ) == "Press style", "A built-in name was accepted" );
            return;

            string? Renamed( string name )
            {
                studio.DialogAnswers.RenameBookDesign = _ => Task.FromResult<string?>( name );
                Execute( studio, "rename-book-design" );
                return BookThemes.Catalog( studio.Session.Project.After! ).Single( theme => theme.Id == saved.Id ).Name;
            }
        } );

        // Issue #261: exporting a book design writes a portable file without changing the book; issue #260 added importing it,
        // with a colliding name only after confirmation. Issue #501 (TD-54): the suggested file name is not checked, so it is a
        // discard.
        Test( "Export and import book design write a portable file without changing the book and import a colliding name only after confirmation",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            var revision = Snapshot( studio.Session.Project.After! );
            var path = Path.Combine( TempDirectory, "exported.bpdesign" );
            string? offered = null;
            studio.Files.SavePath = ( _, pattern ) =>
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
                && studio.GlobalStatus.Text == UiText.Format( FormattingText.BookDesignImported, previewed!.Design.Name ),
                "The confirmed import was not saved: " + studio.GlobalStatus.Text );
        } );

        Test( "Book colors apply a chosen palette as the book's own stylesheet, cancel without edits and undo",
            () =>
        {
            var ( studio, package, original ) = OpenContentsPackage();
            var offered = OfferedPalettes( studio );
            Check( offered.Count > 1 && BookPalette.Read( studio.Session.Project.After! ) is null, "Cancelling applied a palette or none was offered" );

            Execute( studio, "book-colors:" + offered[ 1 ].Value );
            Check( BookPalette.Read( studio.Session.Project.After! ) is { } palette && palette.Name == offered[ 1 ].Caption
                && studio.GlobalStatus.Text == UiText.Format( FormattingText.BookColorsApplied, offered[ 1 ].Caption ),
                "The palette was not applied: " + studio.GlobalStatus.Text );
            Execute( studio, "use-design-colors" );
            Check( BookPalette.Read( studio.Session.Project.After! ) is null && studio.GlobalStatus.Text == FormattingText.BookUsesDesignColors, "Design colors did not replace the palette" );
            Execute( studio, "undo" );
            Check( BookPalette.Read( studio.Session.Project.After! ) is not null, "Undo did not restore the palette" );
            UndoRestoresPackage( studio, package, original, 1 );
        } );

        Test( "Custom book colors save a named palette, offer it for reuse, cancel without edits and refuse a taken name",
            () =>
        {
            var ( studio, package, original ) = OpenContentsPackage();
            IReadOnlyCollection<string>? taken = null;
            studio.DialogAnswers.CustomBookPalette = names =>
            {
                taken = names;
                return Task.FromResult<BookDesignPalette?>( null );
            };
            Execute( studio, "custom-book-colors" );
            Check( taken is { Count: > 0 } && studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ), "Cancelling changed the book" );

            studio.DialogAnswers.CustomBookPalette = _ => Task.FromResult<BookDesignPalette?>( new( "House", [ "#ffffff", "#111111", "#222222", "#333333", "#444444" ] ) );
            Execute( studio, "custom-book-colors" );
            var offered = OfferedPalettes( studio );
            Check( BookPalette.Read( studio.Session.Project.After! ) is { Name: "House" } && offered.Any( option => option.Caption == "House" ), "The custom palette was not applied or offered again" );
            UndoRestoresPackage( studio, package, original, 1 );
        } );

        Test( "Restore original design is offered only after a design, restores the pre-design styling and undoes", CheckRestoreOriginalDesign );
    }

    private void CheckRestoreOriginalDesign()
    {
        var ( studio, package, original ) = OpenContentsPackage();
        Check( studio.SearchCommandsFor( "restore-book-design" ).Single( match => match.Id == "restore-book-design" ).DisabledReason is not null, "Restore was offered before any design" );
        Execute( studio, "apply-design:" + BookThemes.Presets[ 2 ].Id );
        Check( BookDesignOrigin.IsAvailable( studio.Session.Project.After! ), "Applying a design did not record the original styling" );
        Execute( studio, "restore-book-design" );
        Check( !BookDesignOrigin.IsAvailable( studio.Session.Project.After! ) && studio.Session.Project.After!.Resources[ package ].SequenceEqual( original )
            && studio.GlobalStatus.Text == FormattingText.OriginalBookDesignRestored,
            "The original styling was not restored: " + studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Check( BookDesignOrigin.IsAvailable( studio.Session.Project.After! ), "Undo did not bring the design back" );
        UndoRestoresPackage( studio, package, original, 1 );
    }
}
