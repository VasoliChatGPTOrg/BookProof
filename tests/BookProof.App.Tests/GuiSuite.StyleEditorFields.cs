namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #377 (c7e4e722, "Add font, unit and color helpers to the style definition editor"): the command gives the
    // editor the book and the number of uses. Issue #677: the checks of the editor's own fields moved with the dialog
    // to the Formatting module's suite (FormattingSuite.EditorDialogs.cs); this half needs the window and its command.
    private void StyleEditorFields() => Test( "The modify-style command gives the style editor the live book and the real number of uses, and cancelling changes nothing",
        () =>
    {
        var studio = OpenDemoDesign();
        var book = studio.Session.Project.After!;
        var revision = Snapshot( book );
        var body = BookStyles.Catalog( book ).Single( style => style.Id == BookStyles.BodyId );
        studio.DialogAnswers.Style = _ => Task.FromResult<NamedStyle?>( null );
        Execute( studio, "modify-style:" + BookStyles.BodyId );
        var expected = StyleUsage.Locate( book, [ body ] ).Sum( entry => entry.Uses.Length );
        Check( studio.DialogAnswers.StyleContext is { } context && ReferenceEquals( context.Book, book ) && context.Uses == expected && expected > 0, "The command did not give the editor the book and the number of uses" );
        Check( BookUntouched( studio, revision ), "Cancelling the editor changed the book" );
        studio.CloseTestSession();
    } );

    // Issue #376 (878454d6, "Edit book designs by role"): the command saves the definition without applying it.
    // Issue #677: the checks of the editor's roles and fields moved with the dialog to the Formatting module's suite
    // (FormattingSuite.EditorDialogs.cs); this half needs the window and its command.
    private void DesignRoleEditor() => Test( "The new-book-design command leaves the book when cancelled and saves the definition without applying it",
        () =>
    {
        var studio = OpenDemoDesign();
        var revision = Snapshot( studio.Session.Project.After! );
        var initial = BookThemes.Duplicate( BookThemes.Presets[ 0 ], "Roles" );
        var heading = initial.Styles.Single( style => style.Id == BookStyles.HeadingId( 1 ) );
        var saved = BookThemes.Validate( initial with
        {
            Styles = [ .. initial.Styles.Select( style => style.Id == heading.Id ? style with
            {
                Properties = style.Properties.SetItem( CssProperties.FontSize, "2.4em" )
            } : style ) ]
        } );

        // Cancelling the command leaves the book; saving stores the definition and does not restyle the documents.
        studio.DialogAnswers.DesignDefinition = ( _, _ ) => Task.FromResult<BookTheme?>( null );
        Execute( studio, "new-book-design" );
        Check( BookUntouched( studio, revision ), "Cancelling the design editor changed the book" );
        studio.DialogAnswers.DesignDefinition = ( _, _ ) => Task.FromResult<BookTheme?>( saved );
        Execute( studio, "new-book-design" );
        Settle( studio );
        var book = studio.Session.Project.After!;
        Check( BookThemes.Catalog( book ).Any( theme => theme.Id == saved.Id && theme.Styles.Single( style => style.Id == heading.Id ).Properties[ CssProperties.FontSize ] == "2.4em" ),
            "The saved design is not in the book's catalog: " + studio.GlobalStatus.Text );
        Check( book.Documents.All( document => revision[ document.Path ].SequenceEqual( book.Resources[ document.Path ] ) ), "Saving a design definition restyled the documents" );
        studio.CloseTestSession();
    } );
}
