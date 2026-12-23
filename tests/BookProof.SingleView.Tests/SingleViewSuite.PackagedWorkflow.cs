using Workflow = Vipl.BookProof.App.PackagedWorkflow;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    internal void PackagedWorkflow() => InScratch( directory =>
    {
        var ( view, _, studio ) = Open( 390, 844, true );
        var lines = new List<string>();
        var run = new Workflow( studio, directory, lines.Add ).RunAsync();
        Await( run );
        view.Close();

        Assert.True( run.Result, string.Join( Environment.NewLine, lines ) );
        string[] steps = [ "demo", "edit", "reason", "export", "reopen", "scan" ];
        Assert.Equal( steps, lines.SkipLast( 1 ).Select( line => line.Split( ": " )[ 1 ] ) );
        Assert.All( lines.SkipLast( 1 ), line => Assert.StartsWith( "BookProof smoke passed: ", line, StringComparison.Ordinal ) );
        Assert.Equal( Workflow.Completed, lines[ ^ 1 ] );
        Assert.True( File.Exists( Path.Combine( directory, Workflow.ExportName ) ) );
    } );

    internal void PackagedWorkflowFailure() => InScratch( directory =>
    {
        var report = Path.Combine( Path.GetTempPath(), Workflow.ReportName );
        File.Delete( report );
        var ( view, _, studio ) = Open( 390, 844, true );
        Assert.False( File.Exists( report ), "The demo alone started the packaged workflow" );
        var lines = new List<string>();
        var run = new Workflow( studio, Path.Combine( directory, "missing" ), lines.Add ).RunAsync();
        Await( run );
        view.Close();

        Assert.False( run.Result );
        Assert.True( lines[ ^ 1 ].StartsWith( Workflow.Failed + "export: ", StringComparison.Ordinal ) && lines[ ^ 1 ].Contains( "missing", StringComparison.Ordinal ),
            "The failed export gave no reason: " + lines[ ^ 1 ] );
        Assert.DoesNotContain( Workflow.Completed, lines );
    } );

    private static void InScratch( Action<string> check )
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-workflow-" );
        try
        {
            check( directory.FullName );
        }
        finally
        {
            directory.Delete( true );
        }
    }
}
