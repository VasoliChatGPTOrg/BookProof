using System.Collections.Concurrent;
using BookProofApp = Vipl.BookProof.App.App;
using Workflow = Vipl.BookProof.App.PackagedWorkflow;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    // #691, Android 2704. The normal entry point used to wait for its own Opened handler before reporting the first step.
    internal static async Task PackagedLaunchAsync()
    {
        var saved = BookProofApp.StartupArguments;
        var report = Path.Combine( Path.GetTempPath(), Workflow.ReportName );
        var view = new Avalonia.Controls.Window
        {
            Width = 390,
            Height = 844
        };
        try
        {
            File.Delete( report );
            BookProofApp.StartupArguments = [ "--demo", Workflow.Argument ];
            var host = BookProofApp.CreateSingleView();
            host.TouchInput = true;
            view.Content = host;
            view.Show();
            Settle( view );

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource( TestContext.Current.CancellationToken );
            deadline.CancelAfter( TimeSpan.FromMinutes( 2 ) );
            while ( true )
            {
                var last = File.Exists( report ) ? File.ReadLines( report ).LastOrDefault() : null;
                if ( last == Workflow.Completed || last?.StartsWith( Workflow.Failed, StringComparison.Ordinal ) == true )
                {
                    Assert.Equal( Workflow.Completed, last );
                    return;
                }
                await Task.Delay( 50, deadline.Token );
            }
        }
        finally
        {
            BookProofApp.StartupArguments = saved;
            view.Close();
            Workflow.ClearArtifacts();
        }
    }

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
        var file = Path.Combine( Path.GetTempPath(), Workflow.ReportName );
        File.Delete( file );
        var ( view, _, studio ) = Open( 390, 844, true );
        Assert.False( File.Exists( file ), "The demo alone started the packaged workflow" );
        var lines = new List<string>();
        var run = new Workflow( studio, Path.Combine( directory, "missing" ), lines.Add ).RunAsync();
        Await( run );
        view.Close();

        Assert.False( run.Result );
        Assert.True( lines[ ^ 1 ].StartsWith( Workflow.Failed + "export: ", StringComparison.Ordinal ) && lines[ ^ 1 ].Contains( "missing", StringComparison.Ordinal ),
            "The failed export gave no reason: " + lines[ ^ 1 ] );
        Assert.DoesNotContain( Workflow.Completed, lines );
    } );

    internal void PackagedWorkflowStall() => InScratch( directory =>
    {
        var ( view, _, studio ) = Open( 390, 844, true );
        var held = new TaskCompletionSource();
        studio.Events.Start( () => held.Task );
        var lines = new ConcurrentQueue<string>();
        var reported = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var run = new Workflow( studio, directory, Write ).RunAsync( TimeSpan.FromMilliseconds( 200 ) );
        Await( reported.Task );
        held.SetResult();
        Await( run );
        view.Close();

        Assert.False( run.Result );
        var line = Assert.Single( lines );
        Assert.StartsWith( Workflow.Failed + "demo: TimeoutException: ", line, StringComparison.Ordinal );
        Assert.Contains( "event handler", line, StringComparison.Ordinal );
        return;

        void Write( string text )
        {
            lines.Enqueue( text );
            reported.TrySetResult();
        }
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
