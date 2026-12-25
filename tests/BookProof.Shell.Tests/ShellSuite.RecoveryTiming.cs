using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Dialogs;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

// SAVE-09 (#52), "failures/cancellation never claim success or lose drafts": what a crash, a close or a restore at a bad moment may cost.
public sealed partial class ShellSuite
{
    private static readonly TimeSpan RecoveryPause = TimeSpan.FromSeconds( 15 );

    // Each edit restarted the wait, so somebody who typed without a pause of 15 seconds had no recovery version at all.
    [ AvaloniaFact( DisplayName = "Typing without a pause still reaches a recovery version" ) ]
    public async Task ContinuousTypingIsRecorded()
    {
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-typing" );
        try
        {
            var session = await GeneratedProjectSession();
            SteppedClock clock = new();
            var recorded = 0;
            using WorkspaceRecovery recovery = new( root.FullName, () => session, CountedPath, () => ( int ) RecoveryPause.TotalMilliseconds, error => Assert.Fail( error.Message ), clock );
            var elapsed = TimeSpan.Zero;
            while ( recorded == 0 && elapsed < RecoveryPause * 10 )
            {
                TypeInRecoveredBook( session, "x" );
                recovery.Schedule();
                clock.Advance( RecoveryPause * 0.5 );
                elapsed += RecoveryPause * 0.5;
                Dispatcher.UIThread.RunJobs();
            }

            Assert.True( recorded == 1 && elapsed <= RecoveryPause * 5, $"{recorded} versions after {elapsed} of typing" );
            await recovery.WriteAsync();
            return;

            string? CountedPath()
            {
                recorded ++;
                return null;
            }
        }
        finally
        {
            root.Delete( true );
        }
    }

    // A pause that ended while the version before it was still being written recorded nothing, and nothing asked again.
    [ AvaloniaFact( DisplayName = "Work that changes while a recovery version is written gets a version of its own" ) ]
    public async Task ChangesDuringRecoveryWriteAreRecorded()
    {
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-during" );
        try
        {
            var session = await GeneratedProjectSession();
            using WorkspaceRecovery recovery = new( root.FullName, () => session, () => null, () => 1000, error => Assert.Fail( error.Message ) );
            TypeInRecoveredBook( session, "first" );
            var writing = recovery.WriteAsync();
            var latest = TypeInRecoveredBook( session, "second" );
            await recovery.WriteAsync();
            Assert.True( writing.IsCompleted );
            var newest = Directory.GetDirectories( recovery.Directory ).Order( StringComparer.Ordinal ).Last();
            var drafts = await RecoverySession.LoadDraftsAsync( new( newest, default, null, null, 0, 0 ), TestContext.Current.CancellationToken );
            Assert.Equal( latest, drafts.Single().Source );
        }
        finally
        {
            root.Delete( true );
        }
    }

    // The folder was deleted under the writer: closing could fail, or the closed work was offered again at the next start.
    [ AvaloniaFact( DisplayName = "Closing while a recovery version is written ends the write and leaves nothing to recover" ) ]
    public async Task ClosingEndsRecoveryWrite()
    {
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-closing" );
        try
        {
            var session = await GeneratedProjectSession();
            session.ReplacePdf( [ .. new byte[ 1 << 24 ] ], "scan.pdf", 1, false );
            for ( var round = 0; round < 5; round ++ )
            {
                WorkspaceRecovery recovery = new( root.FullName, () => session, () => null, () => 1000, error => Assert.Fail( error.Message ) );
                var writing = recovery.WriteAsync();
                recovery.Dispose();
                await writing;
                Assert.False( root.EnumerateDirectories().Any(), "The closed workspace left a recovery folder" );
            }
        }
        finally
        {
            root.Delete( true );
        }
    }

    // Two programs that a power failure ended are offered together; restoring the work of one deleted the work of the other.
    [ AvaloniaFact( DisplayName = "Restoring one workspace keeps the recovery versions of the others for the next start" ) ]
    public async Task RestoringKeepsOtherWorkspaces()
    {
        var root = Directory.CreateTempSubdirectory( "bookproof-recovery-two" );
        try
        {
            var session = await GeneratedProjectSession();
            TypeInRecoveredBook( session, "work" );
            List<RecoveryVersion> crashed = [];
            foreach ( var project in new[] { "one.bookproof", "two.bookproof" } )
            {
                using var ended = RecoverySession.Start( root.FullName );
                crashed.Add( await ended.SaveAsync( session, project, TestContext.Current.CancellationToken ) );
                ended.Abandon();
            }

            using WorkspaceRecovery recovery = new( root.FullName, () => session, () => null, () => 1000, error => Assert.Fail( error.Message ) );
            await recovery.OfferAsync( versions => Task.FromResult( new RecoveryDecision( RecoveryAction.Restore, versions.Single( version => version.ProjectPath == "two.bookproof" ) ) ),
                _ => Task.FromResult( true ), _ =>
            {
            } );
            Assert.Equal( "one.bookproof", RecoverySession.FindAbandoned( root.FullName ).Single().ProjectPath );
            Assert.True( Directory.EnumerateDirectories( recovery.Directory ).Any(), "The restored work had no version of its own when the crashed one was removed" );
        }
        finally
        {
            root.Delete( true );
        }
    }

    // A recovery folder that cannot be used may cost the safety net, never the start of the program, a save or the versions that exist.
    [ AvaloniaFact( DisplayName = "An unusable recovery folder is reported, and neither starting nor saving fails" ) ]
    public async Task UnusableRecoveryFolder()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-recovery-unusable" );
        try
        {
            var session = await GeneratedProjectSession();
            TypeInRecoveredBook( session, "work" );
            var file = Path.Combine( folder.FullName, "file" );
            await File.WriteAllTextAsync( file, "", TestContext.Current.CancellationToken );
            List<Exception> failures = [];
            using WorkspaceRecovery blocked = new( file, () => session, () => null, () => 1000, failures.Add );
            await blocked.WriteAsync();
            Assert.Single( failures );
            await blocked.ClearAfterSaveAsync();

            using WorkspaceRecovery recovery = new( folder.FullName, () => session, () => null, () => 1000, failures.Add );
            await recovery.WriteAsync();
            Directory.Delete( recovery.Directory, true );
            await recovery.ClearAfterSaveAsync();
            Assert.Equal( 2, failures.Count );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    private static string TypeInRecoveredBook( EditingSession session, string text )
    {
        var source = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( source, source.Draft.Replace( "</body>", $"<p>{text}</p></body>", StringComparison.Ordinal ) );
        return source.Draft;
    }

    /// <summary>A clock that moves when the test moves it and then ends the waits that are over.</summary>
    private sealed class SteppedClock : TimeProvider
    {
        private readonly List<SteppedTimer> _timers = [];
        private TimeSpan _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now.Ticks;

        internal void Advance( TimeSpan step )
        {
            _now += step;
            foreach ( var timer in _timers.Where( timer => timer.Due <= _now ).ToArray() )
            {
                timer.Dispose();
                timer.Callback( timer.State );
            }
        }

        public override ITimer CreateTimer( TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period )
        {
            SteppedTimer timer = new( this, callback, state );
            timer.Change( dueTime, period );
            return timer;
        }

        private sealed class SteppedTimer( SteppedClock clock, TimerCallback callback, object? state ) : ITimer
        {
            internal TimerCallback Callback => callback;

            internal object? State => state;

            internal TimeSpan Due { get; private set; }

            public bool Change( TimeSpan dueTime, TimeSpan period )
            {
                Dispose();
                if ( dueTime != Timeout.InfiniteTimeSpan )
                {
                    Due = clock._now + dueTime;
                    clock._timers.Add( this );
                }

                return true;
            }

            public void Dispose() => clock._timers.Remove( this );

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
