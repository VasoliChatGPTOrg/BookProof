[ assembly: SupportedOSPlatform( "linux" ) ]
[ assembly: SupportedOSPlatform( "windows" ) ]
[ assembly: SupportedOSPlatform( "macos" ) ]

if ( args.Length == 4 && args[ 0 ] == "--crash-probe" ) return CrashReportChecks.Probe( args );

if ( args.Length == 4 && args[ 0 ] == "--compare-gui" ) return GuiBaselineComparison.Run( args[ 1 ], args[ 2 ], args[ 3 ] );

var temp = Path.Combine( Path.GetTempPath(), "bookproof-ui-" + Guid.NewGuid().ToString( "N" ) );

Directory.CreateDirectory( temp );

Environment.SetEnvironmentVariable( "XDG_DATA_HOME", temp );

try
{
    BookProof.App.App.ConfigureFonts( AppBuilder.Configure<BookProof.App.App>().UseHeadless( new AvaloniaHeadlessPlatformOptions
    {
        UseHeadlessDrawing = false
    } ).UseSkia() ).SetupWithoutStarting();
    var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );
    if ( args.Length == 2 && args[ 0 ] is "--capture-dark-workspaces" or "--capture-light-workspaces" )
    {
        WorkspaceCapture.Run( args[ 1 ], args[ 0 ] == "--capture-dark-workspaces" );
        return 0;
    }
    using var suite = new GuiSuite( root, temp );
    if ( args.Length == 2 && args[ 0 ] == "--capture-ribbon" )
        return suite.RenderRibbonCaptures( args[ 1 ] );
    if ( args.Length == 2 && args[ 0 ] == "--capture-gui" )
        return suite.RenderGuiCaptures( args[ 1 ] );
    return suite.Run();
}
finally
{
    Directory.Delete( temp, true );
}
