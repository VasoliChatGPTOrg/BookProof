using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.App;
using Vipl.BookProof.App.Tests;
using Vipl.BookProof.Shell.Preferences;
using BookProofApp = Vipl.BookProof.App.App;
using Workflow = Vipl.BookProof.App.PackagedWorkflow;

namespace Vipl.BookProof.SingleView.Tests;

internal sealed partial class SingleViewSuite
{
    // #691, Android 2704. The normal entry point used to wait for its own Opened handler before reporting the first step.
    internal static async Task PackagedLaunchAsync()
    {
        var saved = BookProofApp.StartupArguments;
        var report = Path.Combine( Path.GetTempPath(), PackagedCheck.ReportName );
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
                if ( last == PackagedCheck.Completed || last?.StartsWith( PackagedCheck.Failed, StringComparison.Ordinal ) == true )
                {
                    Assert.Equal( PackagedCheck.Completed, last );
                    return;
                }
                await Task.Delay( 50, deadline.Token );
            }
        }
        finally
        {
            BookProofApp.StartupArguments = saved;
            view.Close();
            PackagedCheck.ClearArtifacts( Path.GetTempPath(), Workflow.Files );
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
        Assert.Equal( PackagedCheck.Completed, lines[ ^ 1 ] );
        Assert.True( File.Exists( Path.Combine( directory, Workflow.ExportName ) ) );
    } );

    internal void PackagedWorkflowFailure() => InScratch( directory =>
    {
        var file = Path.Combine( Path.GetTempPath(), PackagedCheck.ReportName );
        File.Delete( file );
        var ( view, _, studio ) = Open( 390, 844, true );
        Assert.False( File.Exists( file ), "The demo alone started the packaged workflow" );
        var lines = new List<string>();
        var run = new Workflow( studio, Path.Combine( directory, "missing" ), lines.Add ).RunAsync();
        Await( run );
        view.Close();

        Assert.False( run.Result );
        Assert.True( lines[ ^ 1 ].StartsWith( PackagedCheck.Failed + "export: ", StringComparison.Ordinal ) && lines[ ^ 1 ].Contains( "missing", StringComparison.Ordinal ),
            "The failed export gave no reason: " + lines[ ^ 1 ] );
        Assert.DoesNotContain( PackagedCheck.Completed, lines );
    } );

    internal void PackagedFilesAndRestart() => InScratch( directory =>
    {
        MemoryDocument project = new( "phone.bookproof" ), export = new( "phone.epub" );
        var asked = new List<string>();

        var first = Start( "--demo" );
        Check( write => new PackagedFiles( first.Studio, write ), [ "save", "save again", "export", "open", "leave" ] );
        Assert.Equal( [ "save", "save", "open epub" ], asked );
        // A process that the system ends leaves its versions without the lock that a running one holds.
        var running = new DirectoryInfo( first.Studio.RecoveryDirectory! );
        foreach ( var file in running.EnumerateFiles( "*", SearchOption.AllDirectories ).Where( file => file.Name != "session.lock" ) )
        {
            var copy = Path.Combine( running.Parent!.FullName, "ended", Path.GetRelativePath( running.FullName, file.FullName ) );
            Directory.CreateDirectory( Path.GetDirectoryName( copy )! );
            file.CopyTo( copy );
        }

        first.View.Close();

        var second = Start();
        Check( write => new PackagedRestart( second.Studio, write ), [ "preference", "recovery", "save", "reopen" ] );
        Assert.True( project.Writes == 4 && export.Writes == 1, $"The documents were written {project.Writes} and {export.Writes} times" );
        second.View.Close();
        return;

        ( Avalonia.Controls.Window View, StudioWindow Studio ) Start( params string[] arguments )
        {
            var host = new SingleViewHost();
            var view = new Avalonia.Controls.Window
            {
                Width = 390,
                Height = 844,
                Content = host
            };
            view.Show();
            Settle( view );
            var studio = ( StudioWindow ) BookProofApp.CreateMainWindow( arguments,
                services =>
            {
                services.AddSingleton( new StudioAppearance( Path.Combine( directory, "appearance.json" ) ) );
                services.AddSingleton( new RecoveryLocation( Path.Combine( directory, "recovery" ) ) );
                services.AddSingleton<IWorkspaceStorage>( new ScriptedStorage
                {
                    Documents = Documents()
                } );
            } );
            var files = ( ScriptedStorage ) studio.Storage;
            files.Pick = async ( _, _ ) => await files.Documents.OpenAsync( export );
            files.SavePath = async ( _, pattern ) => await files.Documents.PlaceAsync( pattern == FilePatterns.Epub ? export : project );
            studio.Show();
            Settle( view );
            return ( view, studio );
        }

        PickedDocuments Documents() => new( Path.Combine( directory, "documents" ) )
        {
            Reopen = _ => Task.FromResult<IPickedDocument?>( project )
        };

        void Check( Func<Action<string>, PackagedCheck> create, string[] steps )
        {
            var lines = new List<string>();
            var run = create( lines.Add ).RunAsync();
            Await( run );
            Assert.True( run.Result, string.Join( Environment.NewLine, lines ) );
            asked.AddRange( lines.Where( line => line.StartsWith( PackagedCheck.Asks, StringComparison.Ordinal ) ).Select( line => line[ PackagedCheck.Asks.Length .. ] ) );
            Assert.Equal( steps, lines.Where( line => line.StartsWith( "BookProof smoke passed: ", StringComparison.Ordinal ) ).Select( line => line.Split( ": " )[ 1 ] ) );
        }
    } );

    internal void PackagedWorkflowStall() => InScratch( directory =>
    {
        var ( view, _, studio ) = Open( 390, 844, true );
        var held = new TaskCompletionSource();
        studio.Events.Start( () => held.Task );
        // #675, #691. Only the single-view host exposes the pending work used by the packaged timeout report.
        Assert.Contains( "event handler", studio.PendingWork );
        var lines = new ConcurrentQueue<string>();
        var reported = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var run = new Workflow( studio, directory, Write ).RunAsync( TimeSpan.FromMilliseconds( 200 ) );
        Await( reported.Task );
        held.SetResult();
        Await( run );
        view.Close();

        Assert.False( run.Result );
        var line = Assert.Single( lines );
        Assert.StartsWith( PackagedCheck.Failed + "demo: TimeoutException: ", line, StringComparison.Ordinal );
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
