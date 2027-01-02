using System.Globalization;
using System.Text;
using Vipl.BookProof.App.Tests;
using Xunit.Runner.InProc.SystemConsole;

// #667. The standard runner executes the checks. The commands here render or compare captures and are not tests.
var root = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../" ) );

var captures = Path.Combine( root, "artifacts", "gui-captures" );

var baselines = Path.Combine( root, "tests/BookProof.App.Tests/Baselines" );

// #521: pictures in a chosen interface language, as in: --language sr-Cyrl --capture-gui <folder>
var language = args is [ "--language", var tag, .. ] ? InterfaceLocales.Find( tag ) ?? throw new ArgumentException( "No interface language has the tag " + tag ) : InterfaceLocales.English;

if ( language != InterfaceLocales.English )
{
    args = args[ 2 .. ];
}

return args switch
{
    [ "--project-chapters", var path ] => await ReadChaptersAsync( path ),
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

// #733. Inspect the archive in a separate process without access to the editor session.
static async Task<int> ReadChaptersAsync( string path )
{
    var project = await ReviewProject.LoadAsync( path );
    if ( project.After is not { } book )
        return 1;
    Console.OutputEncoding = Encoding.UTF8;
    foreach ( var document in book.Documents )
    {
        Console.WriteLine( book.GetDocumentSource( document.Path ) );
    }
    return 0;
}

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
    CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = language.InterfaceCulture;
    GuiApplication.BuildAvaloniaApp().SetupWithoutStarting();
    InterfacePresentation.Apply( Application.Current!, language );
    return command();
}
