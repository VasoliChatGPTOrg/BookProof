using Vipl.BookProof.App.Tests;

if ( args is [ "--crash-probe", _, _, _ ] ) return CrashReportChecks.Probe( args );

if ( args is [ "--compare-gui", _, _, _ ] ) return GuiBaselineComparison.Run( args[ 1 ], args[ 2 ], args[ 3 ] );

return HeadlessApplication.Run( "bookproof-ui-",
    temp =>
{
    var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );
    if ( args is [ "--capture-dark-workspaces" or "--capture-light-workspaces", _ ] )
    {
        WorkspaceCapture.Run( args[ 1 ], args[ 0 ] == "--capture-dark-workspaces" );
        return 0;
    }
    using var suite = new GuiSuite( root, temp );
    if ( args is [ "--capture-ribbon", _ ] )
        return suite.RenderRibbonCaptures( args[ 1 ] );
    if ( args is [ "--capture-gui", _ ] )
        return suite.RenderGuiCaptures( args[ 1 ] );
    return suite.Run();
} );
