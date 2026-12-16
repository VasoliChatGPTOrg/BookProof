using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>The sample with a second chapter, a contents entry to a missing anchor and one to a missing file, and a file the manifest does not name.</summary>
    private Book StructureBook() => Task.Run( async () =>
    {
        var book = await Book.LoadAsync( Path.Combine( _repositoryRoot, "samples/revision.epub" ) );
        AddSpineDocument( book, "second", "second.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Second</title></head><body>\n<h1 id='start'>Second chapter</h1>\n<h2 id='target-heading'>Target</h2>\n<p>Text.</p></body></html>" );
        book.Resources[ "stray.css" ] = [ .. "p { color: red; }"u8 ];
        return await WithNavigationAsync( book, "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc'><ol>"
                                                + "<li><a href='book.xhtml'>First chapter</a></li><li><a href='second.xhtml'>Second chapter</a><ol><li><a href='second.xhtml#target-heading'>Target</a></li><li><a href='second.xhtml#lost'>Lost</a></li></ol></li>"
                                                + "<li><a href='missing.xhtml'>Missing</a></li></ol></nav></body></html>" );
    } ).GetAwaiter().GetResult();

    // Issue #463 ("Use actual shared document session, show linked but distinct TOC/spine/manifest/DOM nodes and stable
    // IDs; synchronize selection, exact navigation ..., resource references and invalid links; no duplicate disconnected
    // demo tables"; "Test ... invalid refs and draft preservation"): the overview reads the open revision, follows one
    // selection across the three lists, states broken references, opens a node's place in the real editor and hands
    // editing to the existing commands, without changing the book or a draft.
    private void StructureOverviewChecks()
    {
        StructureOverviewDialogChecks();

        // Issue #463 ("Reorder/split/merge/rename/reparent through existing or individually tracked atomic operations;
        // ... all relevant workspaces reflect changes. Test move across chapters, save/reopen, Undo ..."): the existing
        // spine command moves a document as one undoable step, the structure keeps every node's identifier while the
        // spine order changes, and the order survives saving and reopening the project.
        Test( "Moving a document later in the spine is one undoable step that the structure reflects with unchanged node identifiers and that survives save and reopen",
            () =>
        {
            var studio = OpenRevision( StructureBook() );
            var before = Structure();
            var history = studio.Session.HistoryCount;
            Check( Spine().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ), "The fixture does not start in reading order" );

            SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), "book.xhtml" );
            Execute( studio, "file-move-down" );
            var moved = Structure();
            Check( Spine().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == UiText.Format( UiText.DocumentMoved, "book.xhtml" ),
                "The document did not move later as one step: " + studio.GlobalStatus.Text );
            Check( moved.Spine.Select( node => node.Id ).Order().SequenceEqual( before.Spine.Select( node => node.Id ).Order() ) && moved.Contents.SequenceEqual( before.Contents ) && moved.Manifest.SequenceEqual( before.Manifest ),
                "Moving a spine item changed node identifiers, the contents or the manifest" );

            StructureOverviewRequest? offered = null;
            studio.DialogAnswers.StructureOverview = Cancelled<StructureOverviewRequest, StructureOverviewChoice?>( request => offered = request );
            Execute( studio, "structure-overview" );
            Check( offered!.Structure.Spine.Select( node => node.Path ).SequenceEqual( [ "second.xhtml", "book.xhtml" ] ), "The overview does not show the moved order" );

            Execute( studio, "undo" );
            Check( Spine().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && Structure().Spine.SequenceEqual( before.Spine ), "Undo did not restore the reading order" );
            Execute( studio, "redo" );
            ReopenProject( studio, "structure-moved.bookproof" );
            Check( Spine().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && Structure().Contents.SequenceEqual( before.Contents ), "The moved order did not survive saving and reopening the project" );
            return;
            BookStructure Structure() => BookStructure.Read( studio.Session.Project.After! );
            string[] Spine() => [ .. Structure().Spine.Select( node => node.Path! ) ];
        } );
    }

    private void StructureOverviewDialogChecks() => Test( "The structure overview links contents, spine and manifest nodes of the open revision, follows one selection across them, states broken references and opens a node without changing the book or a draft",
        () =>
    {
        var studio = OpenRevision( StructureBook() );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the overview." );
        var version = studio.Session.ChangeVersion;
        Check( studio.SearchCommandsFor( EpubStructureText.StructureOverviewCommandTitle ).Any( match => match is { Id: "structure-overview", DisabledReason: null } ), "The structure overview is not a searchable, available command" );

        StructureOverviewRequest? offered = null;
        Func<BookStructure, StructureOverviewChoice?> answer = _ => null;
        studio.DialogAnswers.StructureOverview = request =>
        {
            offered = request;
            return Task.FromResult( answer( request.Structure ) );
        };

        // The request is the revision's own structure, opened on the active document.
        Show( _ => null );
        var structure = offered!.Structure;
        Check( offered.ActivePath == studio.State.ActivePath && structure.Contents.Select( node => node.Label ).SequenceEqual( [ "First chapter", "Second chapter", "Target", "Lost", "Missing" ] )
            && structure.Spine.Select( node => node.Path ).SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && structure.Manifest.Any( node => node is { Id: "file:stray.css", Problem: not null } )
            && structure.Contents.Where( node => node.Problem is not null ).Select( node => node.Label ).SequenceEqual( [ "Lost", "Missing" ] ) && structure.Problems == 3,
            "The overview does not show the revision's contents, spine, manifest and broken references" );

        var openedSecond = UiText.Format( EpubStructureText.StructureOverviewOpened, "second.xhtml" );
        Opens( Entry( "Target" ), "second.xhtml", openedSecond, "A contents node was not opened" );
        Check( offered.ActivePath == "book.xhtml", "The overview was not opened on the document that was active" );
        Opens( shown => shown.Spine[ 0 ], "book.xhtml", UiText.Format( EpubStructureText.StructureOverviewOpened, "book.xhtml" ), "A spine node was not opened" );
        Opens( Entry( "Lost" ), "second.xhtml", openedSecond, "An entry with a missing anchor did not open its document" );
        Opens( Entry( "Missing" ), "second.xhtml", EpubStructureText.StructureOverviewContextChanged, "A node without a file was opened" );

        // Editing stays with the existing command: the manifest editor is shown after the overview closed.
        ManifestForm? manifest = null;
        studio.DialogAnswers.Manifest = Cancelled<ManifestForm, ImmutableArray<ManifestItem>?>( form => manifest = form );
        Show( _ => new( null, StructureOverviewDialog.EditManifestCommand ) );
        Check( manifest is { Items.Length: > 0 }, "The overview did not hand the manifest to its editor" );

        // The native dialog follows one selection across the lists and states the broken reference of the chosen node.
        var dialog = new DialogViewWindow( new StructureOverviewDialog( offered with
        {
            ActivePath = "second.xhtml"
        } ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var contents = Find<ListBox>( dialog, "StructureOverviewContents" );
        var spine = Find<ListBox>( dialog, "StructureOverviewSpine" );
        var items = Find<ListBox>( dialog, "StructureOverviewManifest" );
        var go = Find<Button>( dialog, "StructureOverviewGoTo" );
        var note = Find<TextBlock>( dialog, "StructureOverviewNote" );

        Check( spine.SelectedIndex == 1 && contents.SelectedItem?.ToString() == StructureOverviewDialog.Row( structure.Contents[ 1 ], 1 ) && items.SelectedIndex == ManifestIndex( "second.xhtml" )
               && go.IsEnabled && note.Text == UiText.Format( EpubStructureText.StructureOverviewLinked, "second.xhtml", 3, 0, 1 ),
            "The dialog does not open on the active document with its linked nodes selected: " + note.Text );
        SaveCapture( dialog, "structure-overview-dialog.png" );
        contents.SelectedIndex = 0;
        Check( spine.SelectedIndex == 0 && items.SelectedIndex == ManifestIndex( "book.xhtml" ) && go.IsEnabled, "Choosing a contents entry did not select its spine and manifest nodes" );
        contents.SelectedIndex = 4;
        Check( spine.SelectedIndex == - 1 && items.SelectedIndex == - 1 && !go.IsEnabled && note.Text == structure.Contents[ 4 ].Problem && contents.SelectedItem!.ToString()!.Contains( note.Text!, StringComparison.Ordinal ),
            "An entry to a missing file does not state its problem, or still links to other nodes" );
        items.SelectedIndex = structure.Manifest.Length - 1;
        Check( contents.SelectedIndex == - 1 && spine.SelectedIndex == - 1 && !go.IsEnabled && note.Text == ErrorText.StructureFileNotInManifest, "A file the manifest does not name is not stated" );
        Check( studio.Session.ChangeVersion == version, "The structure overview changed the session" );
        CloseKeepingDraft( studio, dialog, buffer, draft, baseline, "The structure overview changed the book or the draft" );
        return;

        void Show( Func<BookStructure, StructureOverviewChoice?> choose )
        {
            answer = choose;
            Execute( studio, "structure-overview" );
            Pump( studio.FollowUpCommandTask );
        }

        // A contents node opens its document in the real editor; a broken anchor opens the document, a missing file opens nothing.
        void Opens( Func<BookStructure, StructureNode> node, string active, string status, string message )
        {
            Show( shown => new( node( shown ) ) );
            Check( studio.State.ActivePath == active && studio.GlobalStatus.Text == status, message + ": " + studio.GlobalStatus.Text );
        }

        static Func<BookStructure, StructureNode> Entry( string label ) => shown => shown.Contents.Single( node => node.Label == label );

        int ManifestIndex( string path ) => structure.Manifest.IndexOf( structure.Find( StructureNodeKind.Manifest, path )! );
    } );
}
