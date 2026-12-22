using Vipl.BookProof.EditorSurfaces;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #220, #233 and #581. The cleanup of a draft is adopted between edits: a command, a dialog or the optimization of the whole
    // book holds it back, and the next request offers it again without a history entry.
    [ Fact( DisplayName = "A style cleanup waits for the command that holds the book" ) ]
    public async Task HoldsCleanupBack()
    {
        await using var host = DraftHost( out var schedule, out var factory );
        await WithDraft( schedule,
            factory,
            async ( session, buffer, worker ) =>
        {
            PassHost window = new( session, worker )
            {
                Busy = true
            };
            DraftStylePass pass = new( window );
            var draft = buffer.Draft;
            pass.Queue();
            await pass.Completion;
            window.Busy = false;
            using ( pass.Pause() )
            {
                pass.Queue();
                await pass.Completion;
            }
            Assert.Equal( draft, buffer.Draft );
            Assert.Empty( window.Shown() );

            pass.Queue();
            await pass.Completion;
            Assert.Contains( ">one two</span>", buffer.Draft, StringComparison.Ordinal );
            Assert.Equal( [ "reading", "status", "styles" ], window.Shown() );
            Assert.False( session.CanUndo );
        } );
    }

    // #474, #648 and #581. A failure is shown for the book that is still open, never for one that was replaced meanwhile.
    [ Fact( DisplayName = "A failed style cleanup is reported only while its book is open" ) ]
    public async Task ReportsFailedCleanup()
    {
        await using var host = DraftHost( out var schedule, out var factory );
        await WithDraft( schedule,
            factory,
            async ( session, _, worker ) =>
        {
            PassHost window = new( session, worker );
            DraftStylePass pass = new( window );
            schedule.Delay = _ => throw new InvalidOperationException( "failed" );
            pass.Queue();
            await pass.Completion;
            Assert.Equal( [ FormattingText.OptimizeStyles + ": failed" ], window.Shown() );
            schedule.Delay = _ =>
            {
                window.Optimizer = null;
                throw new InvalidOperationException( "failed" );
            };
            pass.Queue();
            await pass.Completion;
            Assert.Empty( window.Shown() );
        } );
    }

    /// <summary>A window without an open editor. The log keeps what the cleanup refreshed.</summary>
    private sealed class PassHost( EditingSession session, DraftStyleOptimizer worker ) : IDraftStyleHost
    {
        private readonly List<string> _log = [];

        public EditingSession Session => session;

        public DocumentViews Views { get; } = new();

        public LinkedEditors Linked => throw new InvalidOperationException();

        public DraftStyleOptimizer? Optimizer { get; set; } = worker;

        public bool Closed => false;

        public bool Busy { get; set; }

        public ParagraphSelection? StyleSelection { get; set; }

        public string[] Shown() => TakeShown( _log );

        public void CaptureReading() => _log.Add( "reading" );

        public void UpdateDocumentStatus() => _log.Add( "status" );

        public void RefreshStyles() => _log.Add( "styles" );

        public void ReportFailure( Exception failure, string operation, string? message ) => _log.Add( operation + ": " + failure.Message );
    }
}
