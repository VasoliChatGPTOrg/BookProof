namespace Vipl.BookProof.App.Tests;

// Issue #463 ("Use actual shared document session, show linked but distinct TOC/spine/manifest/DOM nodes and stable IDs; synchronize selection,
// exact navigation and effective metadata, resource references and invalid links; no duplicate disconnected demo tables"). The approved V17
// mock-up (#421) shows the structure of the book together with the text in the Structure workspace. A docked pane does so in place of the
// former overview dialog. Its commands, texts and choices have their own checks in BookProof.EpubStructure.Tests.
public sealed partial class NavigationChecks
{
    private static PaneControls Structure( StudioWindow studio ) => Pane( studio, "StudioStructure" );

    private static string StructureRow( StructureNode node, int broken = 0 )
    {
        var problem = node.Problem ?? ( broken == 0 ? null : UiText.Format( EpubStructureText.StructureBrokenLinks, broken ) );
        return problem is null ? node.Label : UiText.Format( EpubStructureText.StructureOverviewProblemRow, node.Label, problem );
    }

    private static string SpineRow( int number, string path ) => UiText.Format( EpubStructureText.StructureOverviewSpineRow, number, path );

    // Issue #463 ("Reorder/split/merge/rename/reparent through existing or individually tracked atomic operations;
    // ... all relevant workspaces reflect changes. Test move across chapters, save/reopen, Undo ..."): the existing
    // spine command moves a document as one undoable step, the structure keeps every node's identifier while the
    // spine order changes, and the order survives saving and reopening the project.
    [ AvaloniaFact( DisplayName = "Moving a document later in the spine is one undoable step that the structure reflects with unchanged node identifiers and that survives save and reopen" ) ]
    public void MovingDocumentLaterInSpineIsOneUndoableStep()
    {
        var studio = OpenRevision( StructureBook() );
        var before = Read();
        var history = studio.Session.HistoryCount;
        Assert.True( Spine().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ), "The fixture does not start in reading order" );
        Execute( studio, "structure-overview" );

        SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), "book.xhtml" );
        Execute( studio, "file-move-down" );
        var moved = Read();
        Assert.True( Spine().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && studio.Session.HistoryCount == history + 1 && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.DocumentMoved, "book.xhtml" ),
            "The document did not move later as one step: " + studio.GlobalStatus.Text );
        Assert.True( moved.Spine.Select( node => node.Id ).Order().SequenceEqual( before.Spine.Select( node => node.Id ).Order() ) && moved.Contents.SequenceEqual( before.Contents ) && moved.Manifest.SequenceEqual( before.Manifest ),
            "Moving a spine item changed node identifiers, the contents or the manifest" );
        Shows( "second.xhtml", "book.xhtml" );

        Execute( studio, "undo" );
        Assert.True( Spine().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && Read().Spine.SequenceEqual( before.Spine ), "Undo did not restore the reading order" );
        Shows( "book.xhtml", "second.xhtml" );
        Execute( studio, "redo" );
        ReopenProject( studio, "structure-moved.bookproof" );
        Assert.True( Spine().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && Read().Contents.SequenceEqual( before.Contents ), "The moved order did not survive saving and reopening the project" );
        Shows( "second.xhtml", "book.xhtml" );
        return;

        BookStructure Read() => BookStructure.Read( studio.Session.Project.After! );

        string[] Spine() => [ .. Read().Spine.Select( node => node.Path! ) ];

        void Shows( params string[] order )
        {
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( order.Select( ( path, index ) => SpineRow( index + 1, path ) ), Structure( studio ).Rows( "Spine" ) );
        }
    }

    // "Test ... invalid refs and draft preservation". The pane reads the open revision, follows one choice across its lists, states what is
    // broken, opens a node in the real editor and hands editing to the existing commands, without changing the book or a draft.
    [ AvaloniaFact( DisplayName = "The Structure pane links contents, reading order and files of the open revision, states broken references and opens a node without changing the book or a draft" ) ]
    public void StructurePaneChecks()
    {
        var studio = OpenRevision( StructureBook() );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the overview." );
        var version = studio.Session.ChangeVersion;
        Assert.True( studio.SearchCommandsFor( EpubStructureText.StructureOverviewCommandTitle ).Any( match => match is { Id: "structure-overview", DisabledReason: null } ), "The structure is not a searchable, available command" );
        Execute( studio, "structure-overview" );
        var pane = Structure( studio );
        Assert.True( studio.ToolDock!.IsSelected( EpubStructureModule.StructurePane ) && pane.Visible( "Contents" ), "The command does not show the structure" );

        // The pane shows the revision's own structure and opens on the active document. The navigation document holds both broken links.
        var structure = BookStructure.Read( studio.Session.Project.After! );
        Assert.Equal( structure.Contents.Select( node => StructureRow( node ) ), pane.Rows( "Contents" ) );
        Assert.Equal( structure.Manifest.Select( node => StructureRow( node, node.Path == "nav.xhtml" ? 2 : 0 ) ), pane.Rows( "Files" ) );
        Assert.True( structure.Contents.Where( node => node.Problem is not null ).Select( node => node.Label ).SequenceEqual( [ "Lost", "Missing" ] ) && structure.Manifest[ ^ 1 ] is { Id: "file:stray.css", Problem: not null },
            "The fixture has no broken references" );
        Assert.Equal( ( "First chapter", SpineRow( 1, "book.xhtml" ), "book.xhtml" ), Chosen() );
        Assert.Contains( "p · Drafted before the overview.", pane.Rows( "Blocks" ) );

        Opens( "Contents", "Target", "second.xhtml" );
        Assert.Equal( "target-heading", studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId );
        Opens( "Spine", SpineRow( 1, "book.xhtml" ), "book.xhtml" );
        Assert.Equal( ( "First chapter", SpineRow( 1, "book.xhtml" ), "book.xhtml" ), Chosen() );
        Opens( "Contents", "Lost", "second.xhtml" );
        Pump( pane.ChooseAsync( "Contents", "Missing" ) );
        Assert.Equal( ( StructureRow( structure.Contents[ ^ 1 ] ), null, null ), Chosen() );
        Assert.False( pane.Enabled( "GoTo" ), "A missing file can be opened" );

        // A file that the manifest does not name says so. It has no place in the other lists, and it can be opened to see what it is.
        Opens( "Files", "stray.css", "stray.css" );
        Assert.Equal( ( null, null, StructureRow( structure.Manifest[ ^ 1 ] ) ), Chosen() );

        // Editing stays with the existing command.
        ManifestForm? manifest = null;
        studio.DialogAnswers.Manifest = Cancelled<ManifestForm, ImmutableArray<ManifestItem>?>( form => manifest = form );
        Pump( pane.PressAsync( "EditManifest" ) );
        Assert.True( manifest is { Items.Length: > 0 }, "The pane did not hand the manifest to its editor" );
        Assert.True( studio.Session.ChangeVersion == version && buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), "The pane changed the book or the draft" );
        studio.CloseTestSession();
        return;

        ( string? Contents, string? Spine, string? File ) Chosen() => ( pane.Chosen( "Contents" ), pane.Chosen( "Spine" ), pane.Chosen( "Files" ) );

        // A node opens its document in the real editor, also when the place in it is missing.
        void Opens( string list, string row, string active )
        {
            Pump( pane.ChooseAsync( list, row ) );
            Pump( pane.PressAsync( "GoTo" ) );
            Assert.True( studio.State.ActivePath == active && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.StructureOpened, active ),
                $"{row} did not open {active}: " + studio.GlobalStatus.Text );
        }
    }

    // "synchronize selection, exact navigation". The caret of either view chooses its document, its entry of the contents and its block, and a
    // block opens where it stands. Typing leaves the choice and the caret alone.
    [ AvaloniaFact( DisplayName = "The Structure pane follows the caret in Code and in Design and opens a block at its own place in both" ) ]
    public void StructurePaneFollowsTheCaret()
    {
        var studio = OpenRevision( StructureBook() );
        Execute( studio, "structure-overview" );
        var pane = Structure( studio );
        var typed = PlaceCodeCaret( studio, BookSide.Revision, "second.xhtml", "Text.", 2 );
        Follows( "Target", "p · Text." );
        typed.Document.Insert( typed.CaretOffset, "xx" );
        Follows( "Target", "p · Texxxt." );
        Assert.Equal( "Texx", typed.Text.Substring( typed.CaretOffset - 4, 4 ) );

        Pump( pane.ChooseAsync( "Blocks", "h1#start" ) );
        Pump( pane.PressAsync( "GoTo" ) );
        var opened = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        Assert.True( studio.State is { ActivePath: "second.xhtml", Editor: EditorView.Code } && opened.Text.AsSpan( opened.CaretOffset ).StartsWith( "<h1 id='start'>", StringComparison.Ordinal ),
            "The block did not open at its place in Code: " + opened.Text[ opened.CaretOffset .. ] );

        Execute( studio, "view-design" );
        SelectDesignText( studio, "target-heading", 1, 3 );
        Follows( "Target", "h2#target-heading · Target" );
        Pump( pane.ChooseAsync( "Blocks", "h1#start" ) );
        Pump( pane.PressAsync( "GoTo" ) );
        var start = studio.Session.Open( BookSide.Revision, "second.xhtml" ).Draft.IndexOf( "<h1 id='start'>", StringComparison.Ordinal );
        Assert.True( studio.State is { Editor: EditorView.Design } && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.SourceOffset == start, "The block did not open at its place in Design" );
        Follows( "Second chapter", "h1#start · Second chapter" );
        studio.CloseTestSession();
        return;

        void Follows( string entry, string block )
        {
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( ( entry, SpineRow( 2, "second.xhtml" ), "second.xhtml", block ),
                ( pane.Chosen( "Contents" ), pane.Chosen( "Spine" ), pane.Chosen( "Files" ), pane.Chosen( "Blocks" ) ) );
        }
    }

    // "Test move across chapters, save/reopen, Undo, invalid refs and draft preservation". The reader works with the chapter that the pane shows,
    // the moved blocks open where they are now, and a draft of the text is part of the change.
    [ AvaloniaFact( DisplayName = "Blocks that the Structure pane moves to the next chapter open there with the links to them, and Undo and a reopened project keep the change whole" ) ]
    public void StructurePaneMovesBlocksAcrossChapters()
    {
        var studio = OpenRevision( TwoChapterBook( "<h1 id='h1'>One</h1><p id='p1'>Read <a href='#p2'>the remark</a> first.</p><p id='p2'>A remark.</p>", "<h1 id='target-heading'>Two</h1><p id='p3'>After.</p>" ) );
        Execute( studio, "structure-overview" );
        RewriteDraft( studio, "book.xhtml", "A remark.", "A better remark." );
        var pane = Structure( studio );
        Pump( studio.WhenIdleAsync() );
        Pump( pane.ChooseAsync( "Files", "book.xhtml" ) );
        Pump( pane.ChooseAsync( "Blocks", "p#p2 · A better remark." ) );
        Pump( pane.PressAsync( "BlocksToNext" ) );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.GlobalStatus.Text == UiText.Format( EpubStructureText.BlocksMoved, "second.xhtml" ), "The moved block is not shown where it is: " + studio.GlobalStatus.Text );
        Moved();
        Execute( studio, "undo" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( Source( "book.xhtml" ).Contains( "<a href='#p2'>the remark</a> first.</p><p id='p2'>A better remark.</p>", StringComparison.Ordinal ) && !Source( "second.xhtml" ).Contains( "remark", StringComparison.Ordinal ), "Undo did not bring the block back with its link" );
        Execute( studio, "redo" );
        ReopenProject( studio, "structure-blocks.bookproof" );
        Moved();
        studio.CloseTestSession();
        return;

        string Source( string path ) => studio.Session.Project.After!.GetResourceSource( path );

        void Moved()
        {
            Pump( studio.WhenIdleAsync() );
            Pump( pane.ChooseAsync( "Files", "second.xhtml" ) );
            Assert.Equal( [ "p#p2 · A better remark.", "h1#target-heading · Two", "p#p3 · After." ], pane.Rows( "Blocks" ) );
            Assert.Contains( "<a href='second.xhtml#p2'>the remark</a>", Source( "book.xhtml" ), StringComparison.Ordinal );
        }
    }

    // #421 and #463: the V17 mock-up shows the structure beside the text in this workspace. The first visit and a reset open it, every other
    // visit restores what the reader left there (#412).
    [ AvaloniaFact( DisplayName = "The Structure workspace opens with the structure of the book below the text, keeps it closed for the reader who closes it and opens it again after a reset" ) ]
    public void StructureWorkspacePane()
    {
        var studio = OpenRevision( StructureBook() );
        Assert.True( studio.ToolDock!.IsHidden( EpubStructureModule.StructurePane ), "The structure is open before anybody asks for it" );
        Execute( studio, "workspace-structure" );
        SaveCapture( studio, "structure-workspace.png" );
        Opened();
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceOpened, UiText.WorkspaceStructureTitle ), "Opening the workspace reports its pane instead: " + studio.GlobalStatus.Text );

        Execute( studio, "toggle-panel:" + EpubStructureModule.StructurePane, "workspace-edit" );
        Assert.True( studio.ToolDock.IsHidden( EpubStructureModule.StructurePane ) );
        Execute( studio, "workspace-structure" );
        Assert.True( studio.ToolDock.IsHidden( EpubStructureModule.StructurePane ), "The closed structure is open again" );
        Execute( studio, "layout-reset" );
        Opened();
        studio.CloseTestSession();
        return;

        void Opened()
        {
            studio.UpdateLayout();
            var pane = Structure( studio );
            Assert.True( studio.ToolDock!.IsSelected( EpubStructureModule.StructurePane ) && pane.Visible( "Spine" ), "The structure is not in front" );
            var tools = studio.BottomHost.Bounds.Height;
            Assert.True( tools >= StudioLayout.Number( "StructurePane.MinimumHeight" ) && tools < studio.DocumentHost.Bounds.Height / 2, $"The structure takes {tools} of {studio.DocumentHost.Bounds.Height} from the text" );
        }
    }

    // Issue #463 ("real screenshots per #399"): the structure of a book with a missing file and a lost place, below the text.
    internal void CaptureStructure( GuiCaptureReport report )
    {
        var studio = OpenRevision( StructureBook() );
        Execute( studio, "view-design", "workspace-structure" );
        var pane = Structure( studio );
        Pump( pane.ChooseAsync( "Contents", "Target" ) );
        Pump( pane.PressAsync( "GoTo" ) );
        CapturePane( report, studio, "structure" );
    }
}
