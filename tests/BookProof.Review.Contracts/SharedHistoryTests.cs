using System.Text;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Markup;
using Vipl.BookProof.RichContent;
using Vipl.BookProof.SourceModel;
using Vipl.BookProof.StyleEngine;

namespace Vipl.BookProof.Review.Contracts;

// #678 and #668. Preserve CoreSuite.TransactionalHistory across search, formatting, markers and review.
public sealed class SharedHistoryTests : BookFixtureSuite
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
        Assert.Equal( HistoryScope.Draft, ( await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken ) ).Scope );
        await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == source && !session.HasDrafts );
        await session.StepHistoryAsync( buffer, true, ct: TestContext.Current.CancellationToken );
        await session.StepHistoryAsync( buffer, true, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == typed );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        var hits = SourceSearch.Find( [ new( BookSide.Revision, buffer.Path, buffer.Draft, false ) ], "Typed", ct: TestContext.Current.CancellationToken ).Matches;
        session.ApplyReplacement( session.PreviewReplacement( hits, "Replaced" ) );
        Assert.Equal( HistoryScope.Draft, session.DescribeHistory( buffer, false ).Scope );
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
        await session.ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, change.BeforeText, ct: TestContext.Current.CancellationToken );
        snapshots.Add( await HistoryResourcesAsync( session.Project.After! ) );
        for ( var index = snapshots.Count - 2; index >= 0; index -- )
        {
            Assert.Equal( HistoryScope.Revision, ( await session.StepHistoryAsync( buffer, false, ct: TestContext.Current.CancellationToken ) ).Scope );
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
}
