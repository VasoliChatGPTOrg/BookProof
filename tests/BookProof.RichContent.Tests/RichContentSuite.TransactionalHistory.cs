using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.TransactionalHistory cases and assertions with their owner.
public sealed partial class RichContentSuite
{
    // Introduced by 8a59d52b "Use one history policy for the toolbar editors and overview" (no issue cited): an
    // inactive invalid draft blocks committed history, and the history overview is an immutable snapshot.
    [ Fact( DisplayName = "Committed history stays blocked by an inactive invalid draft and its immutable overview cannot change with later edits" ) ]
    public async Task InactiveDraft()
    {
        var session = await SourceSession();
        var active = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( active, active.Draft.Replace( "Alpha", "Committed", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var previous = session.CaptureHistory( active );
        var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
        session.UpdateDraft( other, "<html" );
        var current = session.CaptureHistory( active );
        Assert.True( previous.Undo.Scope == HistoryScope.Revision && previous.Drafts.Length == 1 );
        Assert.True( current.Undo is { Scope: HistoryScope.PendingDrafts, CanStep: false }
            && current.Drafts.Single( draft => draft.Path == other.Path ) is { Modified: true, SyntaxValid: false } );
        var resources = await HistoryResourcesAsync( session.Project.After! );
        var version = session.ChangeVersion;
        var refused = false;
        try
        {
            await session.StepHistoryAsync( active, false, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException )
        {
            refused = true;
        }

        Assert.True( refused
            && other.Draft == "<html"
            && version == session.ChangeVersion
            && await HistoryMatchesAsync( session.Project.After!, resources ) );
        Assert.True( ( await session.StepHistoryAsync( other, false, ct: TestContext.Current.CancellationToken ) ).Scope == HistoryScope.Draft
            && !session.HasDrafts );
        Assert.Equal( HistoryScope.Revision, session.DescribeHistory( active, false ).Scope );
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        try
        {
            await session.StepHistoryAsync( active, false, cancellation.Token );
            Assert.Fail( "History ignored cancellation" );
        }
        catch ( OperationCanceledException )
        {
        }

        Assert.True( await HistoryMatchesAsync( session.Project.After!, resources ) );
    }

    [ Fact( DisplayName = "A structural operation keeps a preceding valid draft as a separate shared checkpoint and a new committed branch clears Redo" ) ]
    public async Task StructuralHistory()
    {
        var session = await NoteSession( "<p id='target'>Alpha</p>" );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        session.UpdateDraft( buffer, source.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
        var typed = buffer.Draft;
        var caret = typed.IndexOf( "Typed", StringComparison.Ordinal ) + 2;
        await session.EditPageMarkerAsync( buffer, caret, caret, new( "1", "transaction-page" ), ct: TestContext.Current.CancellationToken );
        Assert.Equal( 2, session.CaptureHistory( buffer ).UndoTransactions );
        await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == typed );
        await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == source && session.CaptureHistory( buffer ).RedoTransactions == 2 );
        session.UpdateDraft( buffer, source.Replace( "Alpha", "New branch", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.CaptureHistory( buffer ) is { UndoTransactions: 1, RedoTransactions: 0 }
            && !session.DescribeHistory( buffer, true ).CanStep );
    }
}
