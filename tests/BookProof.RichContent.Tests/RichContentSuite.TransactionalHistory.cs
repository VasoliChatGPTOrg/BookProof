using System.Text;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;
using Vipl.BookProof.DocumentNavigation;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.TransactionalHistory cases and assertions with their owner.
public sealed partial class RichContentSuite
{
    [ Fact( DisplayName = "The shared history route atomically restores source Design replacement style structure and correction transactions in both directions" ) ]
    public async Task SharedHistory()
    {
        var session = await NoteSession( "<p id='target'>Alpha</p>" );
        var original = await Book.LoadBytesAsync( "original.html", Encoding.UTF8.GetBytes( XhtmlSource( "<p>Original</p>" ) ), ct: TestContext.Current.CancellationToken );
        session.SetBook( BookSide.Original, original );
        session.ReplacePdf( [ 1, 2, 3 ], null, 1, preserveAlignment: false );
        var originalBytes = original.OriginalContent.ToArray();
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var snapshots = new List<Dictionary<string, byte[]>> { await HistoryResourcesAsync( session.Project.After! ) };
        session.UpdateDraft( buffer, source.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
        var offset = buffer.Draft.IndexOf( "Typed", StringComparison.Ordinal );
        session.UpdateDraft( buffer, SourceInlineFormatting.Toggle( buffer.Draft, offset, offset + 5, InlineFormat.Bold, ct: TestContext.Current.CancellationToken ).Text );
        var typed = buffer.Draft;
        Assert.True( ( await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken ) ).Scope == HistoryScope.Draft );
        await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == source && !session.HasDrafts );
        await session.StepHistoryAsync( buffer, true, ct: TestContext.Current.CancellationToken );
        await session.StepHistoryAsync( buffer, true, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == typed );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        var hits = SourceSearch.Find( [ new( BookSide.Revision, buffer.Path, buffer.Draft, false ) ], "Typed", ct: TestContext.Current.CancellationToken ).Matches;
        session.ApplyReplacement( session.PreviewReplacement( hits, "Replaced" ) );
        Assert.True( session.DescribeHistory( buffer, false ).Scope == HistoryScope.Draft );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        var caret = buffer.Draft.IndexOf( "Replaced", StringComparison.Ordinal ) + 2;
        await session.EditPageMarkerAsync( buffer, caret, caret, new( "1", "history-page" ), ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        var comparison = ComparisonEngine.Compare( original, session.Project.After!, new(), ct: TestContext.Current.CancellationToken );
        var change = comparison.Changes.First( change => change.AfterLength > 0 );
        session.MarkReviewed( change, true );
        var reviewed = session.Project.Reviewed.ToArray();
        await session.ReplaceChangeAsync( comparison, change, change.BeforeText, ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        for ( var index = snapshots.Count - 2; index >= 0; index -- )
        {
            Assert.True( ( await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken ) ).Scope == HistoryScope.Revision );
            Assert.True( await HistoryMatchesAsync( session.Project.After!, snapshots[ index ] ), "Undo did not restore one complete transaction" );
            if ( index == snapshots.Count - 2 )
            {
                Assert.True( session.Project.Reviewed.Order().SequenceEqual( reviewed.Order() ), "Undo lost the preceding review decisions" );
            }
        }

        Assert.True( !session.DescribeHistory( buffer, false ).CanStep && session.CaptureHistory( buffer ).RedoTransactions == snapshots.Count - 1 );
        for ( var index = 1; index < snapshots.Count; index ++ )
        {
            await session.StepHistoryAsync( buffer, true, ct: TestContext.Current.CancellationToken );
            Assert.True( await HistoryMatchesAsync( session.Project.After!, snapshots[ index ] ), "Redo did not restore one complete transaction" );
        }

        Assert.True( original.OriginalContent.SequenceEqual( originalBytes ) && session.Project.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );
    }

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
        Assert.True( session.DescribeHistory( active, false ).Scope == HistoryScope.Revision );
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
        Assert.True( session.CaptureHistory( buffer ).UndoTransactions == 2 );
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
