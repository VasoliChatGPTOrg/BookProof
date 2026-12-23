using Vipl.BookProof.App.Tests;
using Xunit.Runner.InProc.SystemConsole;

// #667. The standard runner executes the checks. The commands here render or compare captures and are not tests.
var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );

var captures = Path.Combine( root, "artifacts", "gui-captures" );

var baselines = Path.Combine( root, "tests/BookProof.App.Tests/Baselines" );

return args switch
{
    [ "--crash-probe", _, _, _ ] => CrashReportChecks.Probe( args ),
    [ "--approve-gui", .. var names ] => GuiBaselineComparison.Approve( captures, baselines, names ),
    [ "--compare-gui" ] => GuiBaselineComparison.Run( captures, baselines, Path.Combine( root, "artifacts", "gui-differences" ) ),
    [ "--compare-gui", _, _, _ ] => GuiBaselineComparison.Run( args[ 1 ], args[ 2 ], args[ 3 ] ),
    [ "--command-catalog", var path ] => Started( () => ExportCommandCatalog( path ) ),
    [ "--capture-dark-workspaces" or "--capture-light-workspaces", var path ] => Started( () => RenderWorkspaces( path, args[ 0 ] == "--capture-dark-workspaces" ) ),
    [ "--capture-ribbon", var path ] => Started( () => GuiCaptures.RenderRibbon( path ) ),
    [ "--capture-gui" ] => Started( () => GuiCaptures.RenderAll( captures ) ),
    [ "--capture-gui", var path ] => Started( () => GuiCaptures.RenderAll( path ) ),
    [ "--capture-gui", var path, var only ] => Started( () => GuiCaptures.RenderAll( path, only ) ),
    _ => await ConsoleRunner.Run( args )
};

int ExportCommandCatalog( string path )
{
    using ShellChecks checks = new();
    return checks.ExportCommandCatalog( path );
}

int RenderWorkspaces( string path, bool dark )
{
    WorkspaceCapture.Run( path, dark );
    return 0;
}

int Started( Func<int> command )
{
    using GuiDataFolder folder = new();
    GuiApplication.BuildAvaloniaApp().SetupWithoutStarting();
    return command();
}
