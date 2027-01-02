using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    /// <summary>Opens the navigation book as the Revision and returns its bytes before any change and the Book tree.</summary>
    private ( StudioWindow Studio, Dictionary<string, byte[]> Original, TreeView Tree ) OpenNavigationBookTree()
    {
        var studio = OpenRevision( NavigationBook() );
        return ( studio, Snapshot( studio.Session.Project.After! ), Find<TreeView>( studio, "StudioBookTree" ) );
    }

    // #728. Selecting a Files node navigates by package path and leaves the book strip intact.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Files selects only the requested chapter and keeps its book tab" ) ]
    public void SelectsFileInBook()
    {
        var ( studio, original, tree ) = OpenNavigationBookTree();
        Execute( studio, "workspace-edit" );
        studio.State.Scope = BookViewScope.CurrentHtml;
        foreach ( var path in new[] { "second.xhtml", "book.xhtml" } )
        {
            SelectRevisionFile( tree, path );
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( path, studio.State.ActivePath );
            var row = Assert.IsType<TreeViewItem>( tree.SelectedItem );
            var location = Assert.IsType<DocumentLocation>( row.Tag );
            Assert.Equal( path, location.Path );
            Assert.Equal( BookSide.Revision, location.Side );
            Assert.Contains( path, Assert.IsType<string>( row.Header ), StringComparison.Ordinal );
            Assert.True( studio.BookTabs.IsVisible );
            Assert.Equal( BookSide.Revision, Assert.IsType<TabItem>( studio.BookTabs.SelectedItem ).Tag );
            SaveCapture( studio, $"win19-728-file-{Path.GetFileNameWithoutExtension( path )}.png" );
        }
        Assert.True( Preserved( studio.Session.Project.After!, original ) );
    }

    // #39 (fe7d0cf7), #646 and #648. An old add or rename dialog cannot modify another book at the same chapter path.
    [ AvaloniaTheory( DisplayName = "A late file name leaves the replacement revision unchanged" ) ]
    [ InlineData( "file-add-document" ), InlineData( "file-rename" ) ]
    public void LateFileName( string command )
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
        Assert.False( ReferenceEquals( previous, active ) );
        Assert.True( Preserved( active, original ) );
        Assert.True( active.Resources.ContainsKey( "second.xhtml" ) && !active.Resources.ContainsKey( "appendix.xhtml" ) );
        Assert.True( studio.Session is { CanUndo: false, HasDrafts: false } );
    }

    // #646 and #709. The Structure page of V18 shows the file actions as buttons. They need a file of the revision that is selected in Book.
    [ AvaloniaFact( DisplayName = "The chapter buttons of Structure follow the file selected in Book" ) ]
    public void ChapterButtonsFollowSelectedFile()
    {
        var ( studio, _, tree ) = OpenNavigationBookTree();
        tree.SelectedItem = null;
        Dispatcher.UIThread.RunJobs();
        AssertOffered( false );
        SelectRevisionFile( tree, "second.xhtml" );
        AssertOffered( true );
        return;

        void AssertOffered( bool offered )
        {
            foreach ( var id in ( string[] ) [ "file-move-up", "file-move-down", "file-rename", "file-remove", "file-references" ] )
            {
                Assert.Equal( offered, studio.CommandUnavailable( id ) is null );
                Assert.All( studio.Commands[ id ], control => Assert.Equal( offered, control.IsEnabled ) );
            }
        }
    }

    // Issue #39 (EPUB-03): adding, renaming, removing and reordering files are explicit undoable operations that update the
    // manifest, spine and internal references atomically. Issue #501 (TD-54): the answer for the added document does not
    // inspect the request, so it is a discard.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Book renames, reorders and adds revision documents with their links, refuses removing a linked file, follows the active document and undoes each step" ) ]
    public void BookRenamesReordersAndAddsRevisionDocumentsWithLinks()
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
        Assert.True( asked is { Name: "second.xhtml", DocumentTitle: null } && !studio.Session.Project.After!.Resources.ContainsKey( "second.xhtml" ) && Spine().SequenceEqual( new[] { "book.xhtml", "chapter-two.xhtml" } )
            && studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" ).Contains( "href='chapter-two.xhtml#target-heading'", StringComparison.Ordinal ) && studio.State.ActivePath == "chapter-two.xhtml"
            && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.FileRenamed, "second.xhtml", "chapter-two.xhtml" ),
            "Renaming did not move the document, its link and the active document: " + studio.GlobalStatus.Text );

        Select( "chapter-two.xhtml" );
        var version = studio.Session.ChangeVersion;
        Execute( studio, "file-remove" );
        Assert.True( studio.Session.ChangeVersion == version && studio.Session.Project.After!.Resources.ContainsKey( "chapter-two.xhtml" )
            && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.FileOperationFailed, ErrorText.Format( EpubNavigationErrors.TheFileIsStillReferenced, "chapter-two.xhtml", 1, "nav.xhtml" ) ),
            "A linked file was removed: " + studio.GlobalStatus.Text );
        SaveCapture( studio, "win19-755-linked-file-refusal.png" );

        // #755. The spine move changes reading order independently of the navigation label and its anchored backlink.
        Select( "chapter-two.xhtml" );
        var renamed = Snapshot( studio.Session.Project.After! );
        var navigation = studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );
        Assert.Contains( ">Second chapter</a>", navigation, StringComparison.Ordinal );
        List<SpineMoveReview> reviews = [];
        studio.DialogAnswers.SpineMove = review =>
        {
            reviews.Add( review );
            return Task.FromResult( reviews.Count == 2 );
        };
        Execute( studio, "file-move-up" );
        Assert.Single( reviews );
        Assert.Equal( version, studio.Session.ChangeVersion );
        Assert.True( Preserved( studio.Session.Project.After!, renamed ) );
        Assert.Equal( [ "book.xhtml", "chapter-two.xhtml" ], Spine() );
        Execute( studio, "file-move-up" );
        Assert.Collection( reviews, CheckMove, CheckMove );
        Assert.Equal( [ "chapter-two.xhtml", "book.xhtml" ], Spine() );
        var moved = studio.Session.Project.After!;
        var reopened = Completed( Book.LoadBytesAsync( moved.Name, Completed( moved.ExportBytesAsync() ) ) );
        Assert.Equal( Spine(), reopened.Documents.Select( document => document.Path ) );
        Assert.Equal( navigation, reopened.GetDocumentSource( "nav.xhtml" ) );
        var backlink = Assert.Single( BookReferences.Read( reopened ).All, link => link.Target == "chapter-two.xhtml" );
        Assert.Equal( "target-heading", backlink.ElementId );
        Assert.Null( backlink.Broken );
        SaveCapture( studio, "win19-755-moved-chapter.png" );

        Select( "chapter-two.xhtml" );
        studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( "appendix.xhtml", "Appendix" ) );
        Execute( studio, "file-add-document" );
        Assert.True( Spine().SequenceEqual( new[] { "chapter-two.xhtml", "appendix.xhtml", "book.xhtml" } ) && studio.State.ActivePath == "appendix.xhtml"
            && studio.Session.Project.After!.GetDocumentSource( "appendix.xhtml" ).Contains( "<h1>Appendix</h1>", StringComparison.Ordinal ),
            "The new document was not added after the selection and opened" );

        Execute( studio, "undo", "undo" );
        Assert.Equal( [ "book.xhtml", "chapter-two.xhtml" ], Spine() );
        Assert.True( Preserved( studio.Session.Project.After!, renamed ) );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.Resources.Count == original.Count && Preserved( studio.Session.Project.After!, original ), "Undo did not restore the files" );
        studio.CloseTestSession();
        return;

        string[] Spine() => [ .. studio.Session.Project.After!.Documents.Select( document => document.Path ) ];

        void Select( string path ) => SelectRevisionFile( tree, path );

        static void CheckMove( SpineMoveReview review )
        {
            Assert.Equal( "chapter-two.xhtml", review.Path );
            Assert.Equal( "book.xhtml", review.Neighbor );
            var link = Assert.Single( review.References );
            Assert.Equal( "nav.xhtml", link.From );
            Assert.Equal( review.Path, link.Target );
            Assert.Equal( "target-heading", link.ElementId );
            Assert.Null( link.Broken );
        }
    }

    // TD-83 (#636, audit #527): a document added to the Revision becomes the side's remembered document as well as the active
    // path, so returning to the Revision (Edit mode resumes the remembered document) shows it instead of an earlier one.
    // #734. Cancel must leave the previous book alone. Accept must open a typing position below the new heading.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Adding a chapter updates Contents and lets the user type below its heading immediately" ) ]
    public void AddedDocumentIsRememberedForRevision()
    {
        var ( studio, original, tree ) = OpenNavigationBookTree();
        SelectRevisionFile( tree, "second.xhtml" );
        Pump( studio.WhenIdleAsync() );
        Execute( studio, "current-html", "view-design" );
        var version = studio.Session.ChangeVersion;
        FileNameRequest? offered = null;
        studio.DialogAnswers.FileName = Cancelled<FileNameRequest, FileNameChoice?>( request => offered = request );
        Execute( studio, "file-add-document" );
        Assert.NotNull( offered );
        Assert.Equal( version, studio.Session.ChangeVersion );
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        Assert.True( Preserved( studio.Session.Project.After!, original ) );

        studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( "appendix.xhtml", "Appendix" ) );
        Execute( studio, "file-add-document" );
        var revision = studio.Session.Project.After!;
        Assert.True( studio.State.ActivePath == "appendix.xhtml" && studio.State.ActiveResources.GetValueOrDefault( BookSide.Revision ) == "appendix.xhtml",
            "The added document was not remembered for the Revision: " + studio.State.ActiveResources.GetValueOrDefault( BookSide.Revision ) );
        Assert.Contains( "href=\"appendix.xhtml\">Appendix</a>", revision.GetDocumentSource( "nav.xhtml" ), StringComparison.Ordinal );
        var focused = studio.EditorHost.GetVisualDescendants().OfType<EditableDesignParagraph>().Single( paragraph => paragraph.Editor.IsKeyboardFocusWithin );
        Assert.True( string.IsNullOrEmpty( focused.Editor.Text ) );
        studio.KeyTextInput( "Први пасус" );
        var draft = studio.Session.Open( BookSide.Revision, "appendix.xhtml" );
        WaitForUi( () => draft.Draft.Contains( "<p>Први пасус</p>", StringComparison.Ordinal ) );
        Assert.Contains( "<h1>Appendix</h1>", draft.Draft, StringComparison.Ordinal );
        SaveCapture( studio, "win19-734-new-chapter.png" );
        Execute( studio, "mode-edit" );
        Assert.True( studio.State is { ActiveSide: BookSide.Revision, ActivePath: "appendix.xhtml" } && studio.State.ResourceFor( BookSide.Revision, revision ) == "appendix.xhtml",
            "Returning to the Revision in Edit mode lost the added document: " + studio.State.ActivePath );
    }

    // #367 and #679. The file menu exposes references for the selected resource without editing the book.
    [ AvaloniaFact( DisplayName = "Find references lists where the Revision names the file selected in Book and changes nothing" ) ]
    public void FindReferencesListsUsesOfSelectedFile()
    {
        var ( studio, original, tree ) = OpenNavigationBookTree();
        Assert.True( studio.CommandUnavailable( "file-references" ) is null == TreeNodes( tree ).Any( node => ReferenceEquals( node, tree.SelectedItem ) && node.Tag is DocumentLocation or ExplorerResource ),
            "The command's state does not follow the selection in Book" );
        tree.SelectedItem = TreeNodes( tree ).Single( node => node.Tag is DocumentLocation { Side: BookSide.Revision, SourceOffset: null, ElementId: null, Path: "second.xhtml" } );
        Dispatcher.UIThread.RunJobs();
        var item = RequestedMenu( tree ).Items.OfType<MenuItem>().Single( entry => entry.Header as string == EpubStructureText.FindReferences );
        Assert.True( item.IsEnabled, "The resource menu does not offer Find references for a selected file" );

        Execute( studio, "file-references" );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        string[] found = [ .. results.Items.OfType<FindPanelResult>().Select( result => result.Location ) ];
        Assert.True( found.Any( location => location.Contains( "nav.xhtml", StringComparison.Ordinal ) ) && !studio.ToolDock!.IsHidden( "find" )
            && studio.GlobalStatus.Text == UiText.Format( UiText.FileReferencesListed, "second.xhtml", found.Length ),
            "The references were not listed: " + studio.GlobalStatus.Text + " / " + string.Join( "; ", found ) );
        Assert.True( Preserved( studio.Session.Project.After!, original ) && !studio.Session.HasDrafts, "Listing references changed the book" );
    }
}
