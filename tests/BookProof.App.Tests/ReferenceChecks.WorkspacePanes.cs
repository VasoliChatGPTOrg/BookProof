namespace Vipl.BookProof.App.Tests;

// Issues #467 ("docked layout", "notes/index/bibliography", "linked document locations", "original editor controls") and #421: the approved
// V17 mock-up shows the References workspace with the notes, the index and the sources of the book beside the text.
public sealed partial class ReferenceChecks
{
    private static readonly string[] ReferencePanes = [ "notes", RichContentModule.IndexPane, ReferencesModule.SourcesPane ];

    private static PaneControls Index( StudioWindow studio ) => Pane( studio, "StudioIndex" );

    private static string TermRow( string term, int places ) => UiText.Format( RichContentText.IndexPreviewLine, term, places );

    private static string TermPlace( string context, string path ) => UiText.Format( ControlsText.TwoPartDetail, context, path );

    /// <summary>The panes of the References workspace that its docked layout holds.</summary>
    private static string[] DockedReferencePanes( StudioWindow studio ) => [ .. ReferencePanes.Where( pane => !studio.ToolDock!.IsHidden( pane ) ) ];

    // The first visit and a reset open the panes; every other visit restores what the reader left there (#412).
    [ AvaloniaFact( DisplayName = "The References workspace opens with the notes, the index and the sources, keeps what the reader closes and opens them again after a reset" ) ]
    public void ReferencesWorkspacePanes()
    {
        var studio = OpenRevisionSource( CitationLinkSource );
        Assert.Empty( DockedReferencePanes( studio ) );
        Execute( studio, "workspace-references" );
        AssertOpened();
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceOpened, UiText.WorkspaceReferencesTitle ), "Opening the workspace reports its panes instead: " + studio.GlobalStatus.Text );

        Execute( studio, "toggle-panel:" + ReferencesModule.SourcesPane, "workspace-edit" );
        Assert.Empty( DockedReferencePanes( studio ) );
        Execute( studio, "workspace-references" );
        Assert.Equal( [ "notes", RichContentModule.IndexPane ], DockedReferencePanes( studio ) );
        Execute( studio, "layout-reset" );
        AssertOpened();
        studio.CloseTestSession();

        // A window without room for tools beside the text keeps the text. Its panes are ready behind the command that shows them.
        var narrow = OpenRevisionSource( CitationLinkSource );
        GiveCitationRecords( narrow );
        ResizeStudio( narrow, StudioLayout.Number( "Shell.InspectorHideBelow" ) - 1 );
        Execute( narrow, "workspace-references" );
        Assert.True( !narrow.InspectorHost.IsVisible && DockedReferencePanes( narrow ).SequenceEqual( ReferencePanes ), "The panes take the room of the text in a narrow window" );
        Execute( narrow, "reference-usage" );
        Assert.True( narrow.InspectorHost.IsVisible && Sources( narrow ).Visible( "Summary" ), "The command does not show the sources in a narrow window" );
        narrow.CloseTestSession();
        return;

        void AssertOpened()
        {
            Assert.Equal( ReferencePanes, DockedReferencePanes( studio ) );
            Assert.True( studio.InspectorHost.IsVisible && studio.ToolDock!.IsSelected( ReferencesModule.SourcesPane ) && studio.DocumentHost.IsEffectivelyVisible, "The sources are not in front beside the text" );
        }
    }

    [ AvaloniaFact( DisplayName = "The Index pane lists the marked terms of every chapter, opens a place in Code and in Design and follows the index commands and Undo" ) ]
    public void IndexPaneChecks()
    {
        var studio = OpenRevision( TwoChapterBook( "<h1 id='h1'>Terms</h1><p id='p1'>A <span id='i1' epub:type='index-term'>zebra</span> and an <span id='i2' epub:type='index-term'>Apple</span>.</p>",
            "<p id='p2'>Before.</p><p id='p3'>A second <span id='i3' epub:type='index-term'>zebra</span> rests.</p>" ) );
        var baseline = Snapshot( studio.Session.Project.After! );
        Execute( studio, "view-code", "toggle-panel:" + RichContentModule.IndexPane );
        var index = Index( studio );
        Assert.Equal( [ TermRow( "Apple", 1 ), TermRow( "zebra", 2 ) ], index.Rows( "Terms" ) );
        Pump( index.ChooseAsync( "Terms", "zebra" ) );
        Assert.Equal( [ TermPlace( "A zebra and an Apple.", "book.xhtml" ), TermPlace( "A second zebra rests.", "second.xhtml" ) ], index.Rows( "Places" ) );
        var pending = index.Text( "Summary" );
        Assert.True( pending!.Contains( " 3 ", StringComparison.Ordinal ), "The pane does not say how many places the index does not name yet: " + pending );

        // A place opens at its term in the view its document has: the second chapter in Design, the first one in Code.
        Pump( index.ChooseAsync( "Places", "A second" ) );
        Pump( index.PressAsync( "GoTo" ) );
        Assert.True( studio.State is { ActivePath: "second.xhtml", Editor: EditorView.Design } && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId == "i3",
            "The place did not open in Design: " + studio.GlobalStatus.Text );
        Pump( index.ChooseAsync( "Places", "A zebra" ) );
        Pump( index.PressAsync( "GoTo" ) );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( studio.State is { ActivePath: "book.xhtml", Editor: EditorView.Code } && code.Text.AsSpan( code.CaretOffset ).StartsWith( "zebra</span> and", StringComparison.Ordinal ),
            "The place did not open at its term in Code: " + studio.GlobalStatus.Text );

        // The commands of the pane write the index as one step each. The pane then shows the book as it is, and the chosen term stays.
        var ( dialog, inserting ) = OpenViewDialog<GeneratedListDialog>( studio, "insert-index" );
        InvokeTextDialogButton( dialog, ControlsText.Insert, inserting );
        Pump( studio.WhenIdleAsync() );
        Assert.True( index.Text( "Summary" ) != pending && index.Chosen( "Terms" ) == TermRow( "zebra", 2 ), "The pane does not follow the inserted index: " + index.Text( "Summary" ) );
        Execute( studio, "undo" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( index.Text( "Summary" ) == pending && Preserved( studio.Session.Project.After!, baseline ), "Undo did not remove the index in one step" );
        studio.CloseTestSession();
    }

    // Issue #467 ("real screenshots per #399"): the terms of two chapters with an index that misses a place, beside the text.
    internal void CaptureIndex( GuiCaptureReport report )
    {
        var book = TwoChapterBook( "<h1 id='h1'>The judgement of taste</h1><p id='p1'>The <span id='i1' epub:type='index-term'>judgement of taste</span> is not a judgement of cognition, and so it is not logical.</p>"
            + "<p id='p2'>The <span id='i2' epub:type='index-term'>beautiful</span> is what pleases universally without a <span id='i3' epub:type='index-term'>concept</span>.</p>",
            "<h1 id='target-heading'>The sublime</h1><p id='p3'>The <span id='i4' epub:type='index-term'>beautiful</span> in nature concerns the form of the object.</p><section epub:type='index'><h2>Index</h2>"
            + "<ul epub:type='index-entry-list'><li epub:type='index-entry'><span epub:type='index-term'>beautiful</span> <a epub:type='index-locator' href='book.xhtml#i2'>1</a></li><li epub:type='index-entry'>See also: aesthetics</li></ul></section>" );
        var studio = OpenRevision( book );

        // The workspace opens with the sources in front. Showing the index again brings it there.
        Execute( studio, "view-design", "workspace-references", "toggle-panel:" + RichContentModule.IndexPane, "toggle-panel:" + RichContentModule.IndexPane );
        var index = Index( studio );
        Pump( index.ChooseAsync( "Terms", "beautiful" ) );
        Pump( index.PressAsync( "GoTo" ) );
        Assert.True( index.Rows( "Places" ).Length == 2 && index.Enabled( "GoTo" ), "The capture has no places: " + string.Join( " | ", index.Rows( "Terms" ) ) );
        CapturePane( report, studio, "index" );
    }
}
