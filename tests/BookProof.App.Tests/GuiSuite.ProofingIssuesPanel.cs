internal sealed partial class GuiSuite
{
    private void CheckProofingIssuesPanel()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>ﬀ and ﬃ.</p></body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        Execute( studio, "panel-issues" );
        var list = Find<ListBox>( studio, "StudioProofingIssues" );
        var dock = studio.ToolDock!;
        list.SelectedIndex = 1;
        var choice = list.SelectedItem;
        var start = editor.CaretOffset;
        Pump( studio.ChangeToolDockAsync( "float", "issues" ) );
        Check( dock.FloatingWindow( "issues" )!.GetVisualDescendants().Contains( list ) && list.SelectedItem == choice );
        Execute( studio, "panel-issues" );
        Check( dock.IsHidden( "issues" ) && list.SelectedItem == choice && editor.CaretOffset == start );
        Execute( studio, "panel-issues" );
        Check( !dock.IsHidden( "issues" ) && list.SelectedItem == choice );
        Execute( studio, "proof-issue-reveal" );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == "ﬃ", studio.GlobalStatus.Text ?? "" );
        Check( !studio.Session.HasDrafts );

        Pump( studio.ChangeToolDockAsync( "float", "issues" ) );
        Check( dock.IsFloating( "issues" ) && list.SelectedItem == choice );
        var path = Path.Combine( temp, "proofing-panel.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        Check( studio.ToolDock!.IsFloating( "issues" ) );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }
}
