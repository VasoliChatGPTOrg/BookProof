using System.Collections.Concurrent;
using Avalonia.Controls;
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

    // Issue #709, "native screen readers", and WCAG 2.2, 4.1.3: a command that cannot run answers in the status bar while the focus stays where it was. Who asks
    // again hears the answer again, also when it has not changed. A state (#58) is still spoken only when it changes.
    [ AvaloniaFact( DisplayName = "The outcome of a command is spoken every time, a state only when it changes, and nothing after the window has closed" ) ]
    public void SpeaksEveryOutcome()
    {
        StatusAnnouncer announcer = new();
        List<string?> heard = [];
        announcer.Region.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBlock.TextProperty )
            {
                heard.Add( change.NewValue as string );
            }
        };
        var previous = SynchronizationContext.Current;
        QueuedAnnouncementContext context = new();
        try
        {
            SynchronizationContext.SetSynchronizationContext( context );
            Speak( AnnouncementTopic.Outcome, ShellText.WaitForTheDocumentChangeToFinish );
            Speak( AnnouncementTopic.Outcome, ShellText.WaitForTheDocumentChangeToFinish );
            Assert.Equal( 2, heard.Count( text => text == ShellText.WaitForTheDocumentChangeToFinish ) );

            // Saving is the outcome of its command and a new state, and one sentence tells both.
            announcer.Announce( AnnouncementTopic.Save, ShellText.ProjectSaved );
            Speak( AnnouncementTopic.Outcome, ShellText.ProjectSaved );
            Assert.Equal( ShellText.ProjectSaved, announcer.Region.Text );
            announcer.Announce( AnnouncementTopic.Save, ShellText.ProjectSaved );
            Assert.Equal( 3, announcer.SpokenCount );

            announcer.Dispose();
            announcer.Announce( AnnouncementTopic.Outcome, ShellText.ProjectSaved );
            Assert.Equal( 3, announcer.SpokenCount );
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext( previous );
        }

        return;

        void Speak( AnnouncementTopic topic, string message )
        {
            announcer.Announce( topic, message );
            var spoken = announcer.SpokenCount;
            while ( announcer.SpokenCount == spoken )
            {
                context.Take()();
            }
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
