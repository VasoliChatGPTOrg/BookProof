using Vipl.BookProof.EpubNavigation.Localization;
using System.Text.RegularExpressions;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    [ GeneratedRegex( "target-heading" ) ]
    private static partial Regex TargetHeadingReference();

    private const string ContentsNavigation = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body>"
        + "<nav epub:type='toc'><ol><li><a href='book.xhtml'>Book</a></li><li><a href='second.xhtml#target-heading'>Second chapter</a></li></ol></nav>"
        + "<nav epub:type='landmarks'><ol><li><a href='book.xhtml'>Start</a></li></ol></nav></body></html>";

    private Book ContentsBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "nav.xhtml", ContentsNavigation ) );
        return book;
    }

    /// <summary>Makes the table of contents editor report the request it was opened with and close without changes.</summary>
    private static void CancelContents( StudioWindow studio, Action<TocDialogRequest> seen ) => studio.DialogAnswers.Contents = request =>
    {
        seen( request );
        return Task.FromResult<TocForm?>( null );
    };

    // Shared by the Generate TOC and Contents dialog tests: one owner for reading the Revision's navigation document,
    // required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static string ContentsSource( StudioWindow studio ) => studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );

    // Shared by the Generate TOC and Contents dialog tests: one owner for the closing Undo and the check that it restored
    // the fixture's navigation document, with the test's own failure message. Same gate and owner request as above.
    private static void UndoRestoresContents( StudioWindow studio, string message )
    {
        Execute( studio, "undo" );
        Check( ContentsSource( studio ) == ContentsNavigation, message );
    }

    private void ContentsChecks()
    {
        // Issue #273: Generate TOC proposes the headings in spine order, keeps manual entries and writes the navigation only
        // when the editor applies it, as one undoable step.
        Test( "Generate TOC proposes heading entries in spine order for the chosen levels, keeps manual entries and writes only after the editor applies them",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            studio.DialogAnswers.TocLevel = () => Task.FromResult<int?>( null );
            TocDialogRequest? offered = null;
            CancelContents( studio, request => offered = request );
            Execute( studio, "generate-toc" );
            Check( offered is null && Navigation() == ContentsNavigation, "Cancelling the level choice opened the editor" );

            studio.DialogAnswers.TocLevel = () => Task.FromResult<int?>( 2 );
            Execute( studio, "generate-toc" );
            var entries = offered?.Current.Entries ?? [];
            Check( entries.Any( entry => entry is { Href: "second.xhtml#start", Depth: 0 } ) && entries.Any( entry => entry is { Href: "second.xhtml#target-heading", Depth: 1 } )
                                                                                                                  && entries.Any( entry => entry is { Label: "Book", Href: "book.xhtml" } ) && offered!.Describe( entries ).All( row => !row.Blocking ) && Navigation() == ContentsNavigation,
                "The proposal did not hold the headings and the manual entry: " + string.Join( "; ", entries.Select( entry => $"{entry.Depth} {entry.Label} {entry.Href}" ) ) );

            studio.DialogAnswers.TocLevel = () => Task.FromResult<int?>( 1 );
            studio.DialogAnswers.Contents = request => Task.FromResult<TocForm?>( request.Current );
            Execute( studio, "generate-toc" );
            Check( Navigation().Contains( "<a href=\"second.xhtml#start\">Shared title</a>", StringComparison.Ordinal )
                && Navigation().Contains( "<a href=\"second.xhtml#target-heading\">Second chapter</a>", StringComparison.Ordinal )
                && TargetHeadingReference().Matches( Navigation() ).Count == 1,
                "The level 1 proposal did not add the heading and keep the manual entry: " + Navigation() );
            UndoRestoresContents( studio, "Undo did not restore the previous table of contents" );
            return;
            string Navigation() => ContentsSource( studio );
        } );

        // Issue #44 (EPUB-08): the table-of-contents editor validates every applied change; the dialog rewrites the
        // contents in one undoable step, keeps other navs, and Cancel, refusals and a pending navigation draft change
        // nothing.
        Test( "Contents rewrites the table of contents from the dialog as one undoable step, keeps other navs, and leaves Cancel, refusals and a pending navigation draft unchanged",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            var version = studio.Session.ChangeVersion;
            TocDialogRequest? offered = null;
            CancelContents( studio, request => offered = request );
            Execute( studio, "toc" );
            Check( offered is not null && offered.Current.Entries.Select( entry => entry.Label ).SequenceEqual( new[] { "Book", "Second chapter" } )
                && offered.Targets.SequenceEqual( new[] { "book.xhtml", "second.xhtml", "second.xhtml#start", "second.xhtml#target-heading" } )
                && offered.Describe( offered.Current.Entries ).Select( row => row.SpineIndex ).SequenceEqual( new int?[] { 1, 2 } )
                && Navigation() == ContentsNavigation && studio.Session.ChangeVersion == version,
                "Cancel changed the contents or the dialog did not get the entries, targets and spine order" );

            studio.DialogAnswers.Contents = request => Task.FromResult<TocForm?>( request.Current with
            {
                Entries = [ .. request.Current.Entries, new( "Missing", "missing.xhtml", 0 ) ]
            } );
            Execute( studio, "toc" );
            Check( studio.GlobalStatus.Text?.StartsWith( UiText.Format( EpubStructureText.TableOfContentsCouldNotBeChanged, "" ), StringComparison.Ordinal ) == true && Navigation() == ContentsNavigation,
                "An entry to a missing document was applied: " + studio.GlobalStatus.Text );

            studio.DialogAnswers.Contents = request => Task.FromResult<TocForm?>( request.Current with
            {
                Entries = [ request.Current.Entries[ 0 ], new( "Start", "second.xhtml#start", 0 ), request.Current.Entries[ 1 ] with
                {
                    Depth = 1
                } ]
            } );
            Execute( studio, "toc" );
            var written = Navigation();
            Check( studio.GlobalStatus.Text == EpubStructureText.TableOfContentsChanged && studio.Session.Dirty
                && TableOfContents.Read( studio.Session.Project.After! ).Entries.Select( entry => ( entry.Label, entry.Depth ) ).SequenceEqual( new[]
                {
                    ( "Book", 0 ), ( "Start", 0 ), ( "Second chapter", 1 )
                } )
                && written.Contains( "<nav epub:type='landmarks'><ol><li><a href='book.xhtml'>Start</a></li></ol></nav>", StringComparison.Ordinal ),
                "The contents were not rewritten or the landmarks changed: " + written );

            var draft = studio.Session.Open( BookSide.Revision, "nav.xhtml" );
            studio.Session.UpdateDraft( draft, draft.Draft + "<!-- pending -->" );
            studio.DialogAnswers.Contents = _ => throw new CheckFailedException( "Contents must not open over a pending navigation draft" );
            Execute( studio, "toc" );
            Check( studio.GlobalStatus.Text == EpubStructureText.ApplyOrDiscardTheNavigationDraftFirst && Navigation() == written, "Contents opened over a pending navigation draft" );
            draft.Discard();

            UndoRestoresContents( studio, "Undo did not restore the navigation document" );
            return;
            string Navigation() => ContentsSource( studio );
        } );

        Test( "The contents dialog shows each entry's level, target and spine order, edits entries, and keeps Apply disabled while an entry has a new problem",
            () =>
        {
            var book = ContentsBook();
            var current = TableOfContents.Read( book );
            var view = new TableOfContentsDialog( new( current, entries => TableOfContents.Rows( book, current, entries ), TableOfContents.Targets( book, current.NavigationPath ) ) );
            var dialog = TrackView( view );
            dialog.Show();
            var list = dialog.FindControl<ListBox>( "ContentsEntries" )!;
            var label = dialog.FindControl<TextBox>( "ContentsLabel" )!;
            var target = dialog.FindControl<AutoCompleteBox>( "ContentsTarget" )!;
            var problem = dialog.FindControl<TextBlock>( "ContentsProblem" )!;
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, EpubStructureText.ApplyTableOfContents ) );

            Check( list is { ItemCount: 2, SelectedIndex: 0 } && label.Text == "Book" && target.Text == "book.xhtml" && apply.IsEnabled, "The dialog did not show the first entry" );
            list.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Click( "ContentsIndent" );
            Check( view.Candidate().Entries[ 1 ].Depth == 1 && list.SelectedIndex == 1 && label.Text == "Second chapter", "Indent did not nest the selected entry" );

            Click( "ContentsAdd" );
            Check( list is { ItemCount: 3, SelectedIndex: 2 } && !apply.IsEnabled && problem.Text?.Contains( EpubNavigationErrors.EnterATableOfContentsLabel, StringComparison.Ordinal ) == true,
                "A new empty entry did not block Apply: " + problem.Text );
            label.Text = "Start";
            target.Text = "second.xhtml#start";
            Dispatcher.UIThread.RunJobs();
            Check( apply.IsEnabled && problem.Text == "" && view.Candidate().Entries[ 2 ] == new TocEntry( "Start", "second.xhtml#start", 1 ), "Editing the new entry did not resolve its problems" );

            Click( "ContentsUp" );
            Check( view.Candidate().Entries.Select( entry => entry.Label ).SequenceEqual( new[] { "Book", "Start", "Second chapter" } ) && list.SelectedIndex == 1, "Move up did not reorder the entries" );
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Click( "ContentsRemove" );
            Check( view.Candidate().Entries.Select( entry => ( entry.Label, entry.Depth ) ).SequenceEqual( new[] { ( "Start", 0 ), ( "Second chapter", 0 ) } ),
                "Removing an entry did not move its nested entries up a level" );
            dialog.Close();
            return;

            void Click( string name )
            {
                dialog.FindControl<Button>( name )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                Dispatcher.UIThread.RunJobs();
            }
        } );
    }
}
