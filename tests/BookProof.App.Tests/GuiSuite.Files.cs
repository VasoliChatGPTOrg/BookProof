using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>Opens the navigation book as the Revision and returns its bytes before any change and the Book tree.</summary>
    private ( StudioWindow Studio, Dictionary<string, byte[]> Original, TreeView Tree ) OpenNavigationBookTree()
    {
        var studio = OpenRevision( NavigationBook() );
        return ( studio, Snapshot( studio.Session.Project.After! ), Find<TreeView>( studio, "StudioBookTree" ) );
    }

    /// <summary>Selects the Revision file <paramref name="path"/> in the Book tree, as the file commands read their target from it.</summary>
    private static void SelectRevisionFile( TreeView tree, string path )
    {
        tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is DocumentLocation { Side: BookSide.Revision, SourceOffset: null, ElementId: null } location && location.Path == path );
        Dispatcher.UIThread.RunJobs();
    }

    private void FileStructureChecks()
    {
        // #39 (fe7d0cf7), #646 and #648. An old add or rename dialog cannot modify another book at the same chapter path.
        foreach ( var command in new[] { "file-add-document", "file-rename" } )
        {
            Test( "A late file name leaves the replacement revision unchanged for " + command,
                () =>
            {
                var ( studio, _, tree ) = OpenNavigationBookTree();
                SelectRevisionFile( tree, "second.xhtml" );
                var previous = studio.Session.Project.After;
                var incoming = NavigationBook();
                var original = Snapshot( incoming );
                studio.DialogAnswers.FileName = async _ =>
                {
                    await studio.LoadBookAsync( BookSide.Revision, incoming );
                    return new( "appendix.xhtml", "Appendix" );
                };
                Execute( studio, command );
                var active = studio.Session.Project.After!;
                Check( !ReferenceEquals( previous, active ) );
                Check( Preserved( active, original ) );
                Check( active.Resources.ContainsKey( "second.xhtml" ) && !active.Resources.ContainsKey( "appendix.xhtml" ) );
                Check( studio.Session is { CanUndo: false, HasDrafts: false } );
            } );
        }

        // Issue #39 (EPUB-03): adding, renaming, removing and reordering files are explicit undoable operations that update the
        // manifest, spine and internal references atomically. Issue #501 (TD-54): the answer for the added document does not
        // inspect the request, so it is a discard.
        Test( "Book renames, reorders and adds revision documents with their links, refuses removing a linked file, follows the active document and undoes each step",
            () =>
        {
            var ( studio, original, tree ) = OpenNavigationBookTree();

            Select( "second.xhtml" );
            FileNameRequest? asked = null;
            studio.DialogAnswers.FileName = request =>
            {
                asked = request;
                return Task.FromResult<FileNameChoice?>( new( "chapter-two.xhtml", null ) );
            };
            Execute( studio, "file-rename" );
            Check( asked is { Name: "second.xhtml", DocumentTitle: null } && !studio.Session.Project.After!.Resources.ContainsKey( "second.xhtml" ) && Spine().SequenceEqual( new[] { "book.xhtml", "chapter-two.xhtml" } )
                && studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( "href='chapter-two.xhtml#target-heading'", StringComparison.Ordinal ) && studio.State.ActivePath == "chapter-two.xhtml"
                && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.FileRenamed, "second.xhtml", "chapter-two.xhtml" ),
                "Renaming did not move the document, its link and the active document: " + studio.GlobalStatus.Text );

            Select( "chapter-two.xhtml" );
            var version = studio.Session.ChangeVersion;
            Execute( studio, "file-remove" );
            Check( studio.Session.ChangeVersion == version && studio.Session.Project.After!.Resources.ContainsKey( "chapter-two.xhtml" )
                && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.FileOperationFailed, ErrorText.Format( EpubNavigationErrors.TheFileIsStillReferenced, "chapter-two.xhtml", 1, "nav.xhtml" ) ),
                "A linked file was removed: " + studio.GlobalStatus.Text );

            Select( "chapter-two.xhtml" );
            Execute( studio, "file-move-up" );
            Check( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "book.xhtml" } ), "The document did not move earlier in the spine" );

            Select( "chapter-two.xhtml" );
            studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( "appendix.xhtml", "Appendix" ) );
            Execute( studio, "file-add-document" );
            Check( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "appendix.xhtml", "book.xhtml" } ) && studio.State.ActivePath == "appendix.xhtml"
                && studio.Session.Project.After!.GetDocumentSource( "appendix.xhtml" ).Contains( "<h1>Appendix</h1>", StringComparison.Ordinal ),
                "The new document was not added after the selection and opened" );

            Execute( studio, "undo", "undo", "undo" );
            Check( studio.Session.Project.After!.Resources.Count == original.Count && Preserved( studio.Session.Project.After!, original ), "Undo did not restore the files" );
            studio.CloseTestSession();
            return;

            string[] Spine() => [ .. studio.Session.Project.After!.Documents.Select( document => document.Path ) ];

            void Select( string path ) => SelectRevisionFile( tree, path );
        } );

        // TD-83 (#636, audit #527): a document added to the Revision becomes the side's remembered document as well as the active
        // path, so returning to the Revision (Edit mode resumes the remembered document) shows it instead of an earlier one.
        Test( "An added document is remembered for the Revision, so returning to the Revision shows it",
            () =>
        {
            var ( studio, _, tree ) = OpenNavigationBookTree();
            SelectRevisionFile( tree, "second.xhtml" );
            studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( "appendix.xhtml", "Appendix" ) );
            Execute( studio, "file-add-document" );
            var revision = studio.Session.Project.After!;
            Check( studio.State.ActivePath == "appendix.xhtml" && studio.State.ActiveResources.GetValueOrDefault( BookSide.Revision ) == "appendix.xhtml",
                "The added document was not remembered for the Revision: " + studio.State.ActiveResources.GetValueOrDefault( BookSide.Revision ) );
            Execute( studio, "mode-edit" );
            Check( studio.State is { ActiveSide: BookSide.Revision, ActivePath: "appendix.xhtml" } && studio.State.ResourceFor( BookSide.Revision, revision ) == "appendix.xhtml",
                "Returning to the Revision in Edit mode lost the added document: " + studio.State.ActivePath );
            studio.CloseTestSession();
        } );

        // #367 and #679. The file menu exposes references for the selected resource without editing the book.
        Test( "Find references lists where the Revision names the file selected in Book and changes nothing",
            () =>
        {
            var ( studio, original, tree ) = OpenNavigationBookTree();
            Check( studio.CommandUnavailable( "file-references" ) is null == TreeNodes( tree ).Any( node => ReferenceEquals( node, tree.SelectedItem ) && node.Tag is DocumentLocation or ExplorerResource ),
                "The command's state does not follow the selection in Book" );
            tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is DocumentLocation { Side: BookSide.Revision, SourceOffset: null, ElementId: null, Path: "second.xhtml" } );
            Dispatcher.UIThread.RunJobs();
            var item = RequestedMenu( tree ).Items.OfType<MenuItem>().Single( entry => entry.Header as string == EpubStructureText.FindReferences );
            Check( item.IsEnabled, "The resource menu does not offer Find references for a selected file" );

            Execute( studio, "file-references" );
            var results = Find<ListBox>( studio, "StudioFindResults" );
            string[] found = [ .. results.Items.OfType<FindPanelResult>().Select( result => result.Location ) ];
            Check( found.Any( location => location.Contains( "nav.xhtml", StringComparison.Ordinal ) ) && !studio.ToolDock!.IsHidden( "find" )
                && studio.GlobalStatus.Text == UiText.Format( UiText.FileReferencesListed, "second.xhtml", found.Length ),
                "The references were not listed: " + studio.GlobalStatus.Text + " / " + string.Join( "; ", found ) );
            Check( Preserved( studio.Session.Project.After!, original ) && !studio.Session.HasDrafts, "Listing references changed the book" );
            studio.CloseTestSession();
        } );

        // #39 (fe7d0cf7) and #679. Rename retains the file name, while Add also requests a document title.
        Test( "The file name dialog asks for a name, and for a new document also its title",
            () =>
        {
            var renameView = new FileNameDialog( new( EpubStructureText.RenameFile, "second.xhtml" ) );
            var rename = TrackView( renameView );
            rename.Show();
            Check( rename.FindControl<TextBox>( "FileName" ) is { Text: "second.xhtml" } && rename.FindControl<TextBox>( "FileDocumentTitle" ) is null && renameView.Candidate() == new FileNameChoice( "second.xhtml", null ),
                "The rename dialog did not offer only the file name" );
            rename.Close();
            var addView = new FileNameDialog( new( EpubStructureText.AddDocument, "new-document.xhtml", EpubStructureText.NewDocumentTitle ) );
            var add = TrackView( addView );
            add.Show();
            add.FindControl<TextBox>( "FileDocumentTitle" )!.Text = "Appendix";
            Check( addView.Candidate() == new FileNameChoice( "new-document.xhtml", "Appendix" ), "The add dialog did not return the name and title" );
            add.Close();
        } );
    }
}
