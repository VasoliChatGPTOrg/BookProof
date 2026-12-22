using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void AttributeChecks()
    {
        Test( "Attributes renames the selected element's ID with the links to it, adds a permitted class, refuses a duplicate ID and undoes both documents as one step",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var chapter = Chapter();
            var navigation = Navigation();

            SelectHeading();
            AttributeDialogRequest? offered = null;
            studio.DialogAnswers.Attributes = request =>
            {
                offered = request;
                return Task.FromResult<ImmutableArray<ElementAttribute>?>( [ new( "id", "start" ) ] );
            };
            Execute( studio, "element-attributes" );
            Check( offered is { Target.Element: "h2" } && offered.Target.Attributes.SequenceEqual( new ElementAttribute[] { new( "id", "target-heading" ) } ) && offered.Permitted.Contains( "class" )
                && studio.GlobalStatus.Text == UiText.Format( SourceEditingText.AttributesCouldNotBeChanged, ErrorText.Format( BlockEditingErrors.TheIDIsAlreadyUsedInThisDocument, "start" ) )
                && Chapter() == chapter,
                "A duplicate ID was not refused: " + studio.GlobalStatus.Text );

            SelectHeading();
            studio.DialogAnswers.Attributes = _ => Task.FromResult<ImmutableArray<ElementAttribute>?>( [ new( "id", "chapter-two" ), new( "class", "chapter" ) ] );
            Execute( studio, "element-attributes" );
            Check( studio.GlobalStatus.Text == SourceEditingText.AttributesChanged && Chapter().Contains( "<h2 id='chapter-two' class=\"chapter\">Shared title</h2>", StringComparison.Ordinal )
                && Navigation().Contains( "second.xhtml#chapter-two", StringComparison.Ordinal ) && editor.Text == Chapter() && studio.Session.Dirty,
                "The ID, its link and the class were not written: " + studio.GlobalStatus.Text );

            Execute( studio, "undo" );
            Check( Chapter() == chapter && Navigation() == navigation, "Undo did not restore both documents" );
            return;

            string Chapter() => studio.Session.Project.After!.GetDocumentSource( "second.xhtml" );
            string Navigation() => studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );

            void SelectHeading()
            {
                editor.TextArea.Focus();
                editor.Select( editor.Text.IndexOf( ">Shared title</h2>", StringComparison.Ordinal ) + 2, 0 );
                Dispatcher.UIThread.RunJobs();
            }
        } );
    }
}
