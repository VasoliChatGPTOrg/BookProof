using Vipl.BookProof.App.Tests;

var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );

var captures = Path.Combine( root, "artifacts", "gui-captures" );

var baselines = Path.Combine( root, "tests/BookProof.App.Tests/Baselines" );

return args switch
{
    [ "--crash-probe", _, _, _ ] => CrashReportChecks.Probe( args ),
    [ "--approve-gui", .. var names ] => GuiBaselineComparison.Approve( captures, baselines, names ),
    [ "--compare-gui" ] => GuiBaselineComparison.Run( captures, baselines, Path.Combine( root, "artifacts", "gui-differences" ) ),
    [ "--compare-gui", _, _, _ ] => GuiBaselineComparison.Run( args[ 1 ], args[ 2 ], args[ 3 ] ),
    _ => HeadlessApplication.Run( "bookproof-ui-", RunSuite )
};

int RunSuite( string temp )
{
    if ( args is [ "--capture-dark-workspaces" or "--capture-light-workspaces", _ ] )
    {
        WorkspaceCapture.Run( args[ 1 ], args[ 0 ] == "--capture-dark-workspaces" );
        return 0;
    }
    using var suite = new GuiSuite( root, temp );
    return args switch
    {
        [ "--command-catalog", var path ] => suite.ExportCommandCatalog( path ),
        [ "--capture-ribbon", _ ] => suite.RenderRibbonCaptures( args[ 1 ] ),
        [ "--capture-gui" ] => suite.RenderGuiCaptures( captures ),
        [ "--capture-gui", _ ] => suite.RenderGuiCaptures( args[ 1 ] ),
        _ => suite.Run()
    };
}
