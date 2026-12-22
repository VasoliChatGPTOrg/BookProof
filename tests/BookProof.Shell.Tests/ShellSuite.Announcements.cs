using System.Collections.Concurrent;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Status;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // Issues #58 and #669: a newer update owns the full quiet period even when a previous delay has expired and its continuation is
    // waiting to run. Hold the continuations to exercise that order without racing the UI dispatcher. Moved here from
    // GuiSuite.ConfigurationAndStatus (#667).
    [ AvaloniaFact( DisplayName = "An expired announcement cannot publish a newer message before its quiet period ends" ) ]
    public void KeepsQuietPeriod()
    {
        using StatusAnnouncer announcer = new();
        var previous = SynchronizationContext.Current;
        QueuedAnnouncementContext context = new();
        try
        {
            SynchronizationContext.SetSynchronizationContext( context );
            announcer.Announce( AnnouncementTopic.Save, ShellText.Unsaved );
            var expired = context.Take();
            announcer.Announce( AnnouncementTopic.Save, ShellText.ProjectSaved );
            expired();
            Assert.Equal( 0, announcer.SpokenCount );

            context.Take()();
            Assert.Equal( 1, announcer.SpokenCount );
            Assert.Equal( ShellText.ProjectSaved, announcer.Region.Text );
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext( previous );
        }
    }

    private sealed class QueuedAnnouncementContext : SynchronizationContext
    {
        /// <summary>How long a continuation may take before the check fails instead of hanging.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds( 20 );

        private readonly ConcurrentQueue<Action> _continuations = new();

        public override void Post( SendOrPostCallback d, object? state ) => _continuations.Enqueue( () => d( state ) );

        internal Action Take()
        {
            if ( !SpinWait.SpinUntil( () => !_continuations.IsEmpty, Timeout ) || !_continuations.TryDequeue( out var continuation ) )
            {
                throw new TimeoutException( "The announcement did not resume after the quiet period" );
            }
            return continuation;
        }
    }
}
