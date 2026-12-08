using Vipl.BookProof.App.Tests;

return args switch
{
    [ "--crash-probe", _, _, _ ] => CrashReportChecks.Probe( args ),
    [ "--compare-gui", _, _, _ ] => GuiBaselineComparison.Run( args[ 1 ], args[ 2 ], args[ 3 ] ),
    _ => HeadlessApplication.Run( "bookproof-ui-", RunSuite )
};

int RunSuite( string temp )
{
    var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );
    if ( args is [ "--capture-dark-workspaces" or "--capture-light-workspaces", _ ] )
    {
        WorkspaceCapture.Run( args[ 1 ], args[ 0 ] == "--capture-dark-workspaces" );
        return 0;
    }
    using var suite = new GuiSuite( root, temp );
    return args switch
    {
        [ "--capture-ribbon", _ ] => suite.RenderRibbonCaptures( args[ 1 ] ),
        [ "--capture-gui", _ ] => suite.RenderGuiCaptures( args[ 1 ] ),
        _ => suite.Run()
    };
}
