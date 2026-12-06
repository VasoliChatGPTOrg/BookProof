namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task TransactionalHistory()
    {
        await Test( "The shared history route atomically restores source Design replacement style structure and correction transactions in both directions",
            async () =>
            {
                var session = await NoteSession( "<p id='target'>Alpha</p>" ).ConfigureAwait( false );
                var original = await Book.LoadBytesAsync( "original.html", Encoding.UTF8.GetBytes( XhtmlSource( "<p>Original</p>" ) ) ).ConfigureAwait( false );
                session.SetBook( BookSide.Original, original );
                session.ReplacePdf( [ 1, 2, 3 ], null, 1, preserveAlignment: false );
                var originalBytes = original.OriginalContent.ToArray();
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                var snapshots = new List<Dictionary<string, byte[]>>
                {
                    await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false )
                };
                session.UpdateDraft( buffer, source.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
                var offset = buffer.Draft.IndexOf( "Typed", StringComparison.Ordinal );
                session.UpdateDraft( buffer, SourceInlineFormatting.Toggle( buffer.Draft, offset, offset + 5, InlineFormat.Bold ).Text );
                var typed = buffer.Draft;
                Check( ( await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false ) ).Scope == HistoryScope.Draft );
                await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false );
                Check( buffer.Draft == source && !session.HasDrafts );
                await session.StepHistoryAsync( buffer, true ).ConfigureAwait( false );
                await session.StepHistoryAsync( buffer, true ).ConfigureAwait( false );
                Check( buffer.Draft == typed );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                snapshots.Add( await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false ) );

                var hits = SourceSearch.Find( [ new( BookSide.Revision, buffer.Path, buffer.Draft, false ) ], "Typed" ).Matches;
                session.ApplyReplacement( session.PreviewReplacement( hits, "Replaced" ) );
                Check( session.DescribeHistory( buffer, false ).Scope == HistoryScope.Draft );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                snapshots.Add( await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false ) );
                await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ) ).ConfigureAwait( false );
                snapshots.Add( await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false ) );
                var caret = buffer.Draft.IndexOf( "Replaced", StringComparison.Ordinal ) + 2;
                await session.EditPageMarkerAsync( buffer, caret, caret, new( "1", "history-page" ) ).ConfigureAwait( false );
                snapshots.Add( await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false ) );
                var comparison = ComparisonEngine.Compare( original, session.Project.After!, new() );
                var change = comparison.Changes.First( change => change.AfterLength > 0 );
                session.MarkReviewed( change, true );
                var reviewed = session.Project.Reviewed.ToArray();
                await session.ReplaceChangeAsync( comparison, change, change.BeforeText ).ConfigureAwait( false );
                snapshots.Add( await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false ) );

                for ( var index = snapshots.Count - 2; index >= 0; index -- )
                {
                    Check( ( await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false ) ).Scope == HistoryScope.Revision );
                    Check( await HistoryMatchesAsync( session.Project.After!, snapshots[ index ] ).ConfigureAwait( false ), "Undo did not restore one complete transaction" );
                    if ( index == snapshots.Count - 2 )
                    {
                        Check( session.Project.Reviewed.Order().SequenceEqual( reviewed.Order() ), "Undo lost the preceding review decisions" );
                    }
                }
                Check( !session.DescribeHistory( buffer, false ).CanStep && session.CaptureHistory( buffer ).RedoTransactions == snapshots.Count - 1 );
                for ( var index = 1; index < snapshots.Count; index ++ )
                {
                    await session.StepHistoryAsync( buffer, true ).ConfigureAwait( false );
                    Check( await HistoryMatchesAsync( session.Project.After!, snapshots[ index ] ).ConfigureAwait( false ), "Redo did not restore one complete transaction" );
                }
                Check( original.OriginalContent.SequenceEqual( originalBytes ) && session.Project.PdfContent.SequenceEqual( new byte[] { 1, 2, 3 } ) );
            } ).ConfigureAwait( false );

        // Introduced by 8a59d52b "Use one history policy for the toolbar editors and overview" (no issue cited): an
        // inactive invalid draft blocks committed history, and the history overview is an immutable snapshot.
        await Test( "Committed history stays blocked by an inactive invalid draft and its immutable overview cannot change with later edits",
            async () =>
            {
                var session = await SourceSession().ConfigureAwait( false );
                var active = session.Open( BookSide.Revision, "book.xhtml" );
                session.UpdateDraft( active, active.Draft.Replace( "Alpha", "Committed", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var previous = session.CaptureHistory( active );
                var other = session.Open( BookSide.Revision, "chapters/next.xhtml" );
                session.UpdateDraft( other, "<html" );
                var current = session.CaptureHistory( active );
                Check( previous.Undo.Scope == HistoryScope.Revision && previous.Drafts.Length == 1 );
                Check( current.Undo is { Scope: HistoryScope.PendingDrafts, CanStep: false }
                       && current.Drafts.Single( draft => draft.Path == other.Path ) is { Modified: true, SyntaxValid: false } );
                var resources = await HistoryResourcesAsync( session.Project.After! ).ConfigureAwait( false );
                var version = session.ChangeVersion;
                var refused = false;
                try
                {
                    await session.StepHistoryAsync( active, false ).ConfigureAwait( false );
                }
                catch ( InvalidOperationException )
                {
                    refused = true;
                }
                Check( refused && other.Draft == "<html" && version == session.ChangeVersion && await HistoryMatchesAsync( session.Project.After!, resources ).ConfigureAwait( false ) );
                Check( ( await session.StepHistoryAsync( other, false ).ConfigureAwait( false ) ).Scope == HistoryScope.Draft && !session.HasDrafts );
                Check( session.DescribeHistory( active, false ).Scope == HistoryScope.Revision );
                using var cancellation = new CancellationTokenSource();
                await cancellation.CancelAsync().ConfigureAwait( false );
                try
                {
                    await session.StepHistoryAsync( active, false, cancellation.Token ).ConfigureAwait( false );
                    Check( false, "History ignored cancellation" );
                }
                catch ( OperationCanceledException )
                {
                }
                Check( await HistoryMatchesAsync( session.Project.After!, resources ).ConfigureAwait( false ) );
            } ).ConfigureAwait( false );

        await Test( "A structural operation keeps a preceding valid draft as a separate shared checkpoint and a new committed branch clears Redo",
            async () =>
            {
                var session = await NoteSession( "<p id='target'>Alpha</p>" ).ConfigureAwait( false );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var source = buffer.Draft;
                session.UpdateDraft( buffer, source.Replace( "Alpha", "Typed", StringComparison.Ordinal ) );
                var typed = buffer.Draft;
                var caret = typed.IndexOf( "Typed", StringComparison.Ordinal ) + 2;
                await session.EditPageMarkerAsync( buffer, caret, caret, new( "1", "transaction-page" ) ).ConfigureAwait( false );
                Check( session.CaptureHistory( buffer ).UndoTransactions == 2 );
                await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false );
                Check( buffer.Draft == typed );
                await session.StepHistoryAsync( buffer, false ).ConfigureAwait( false );
                Check( buffer.Draft == source && session.CaptureHistory( buffer ).RedoTransactions == 2 );
                session.UpdateDraft( buffer, source.Replace( "Alpha", "New branch", StringComparison.Ordinal ) );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                Check( session.CaptureHistory( buffer ) is { UndoTransactions: 1, RedoTransactions: 0 } && !session.DescribeHistory( buffer, true ).CanStep );
            } ).ConfigureAwait( false );
    }

    private static async Task<Dictionary<string, byte[]>> HistoryResourcesAsync( Book book )
    {
        var exported = await Book.LoadBytesAsync( "history.epub", await book.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
        return exported.Resources.ToDictionary( pair => pair.Key, pair => pair.Value.ToArray() );
    }

    private static async Task<bool> HistoryMatchesAsync( Book book, Dictionary<string, byte[]> expected )
    {
        var actual = await HistoryResourcesAsync( book ).ConfigureAwait( false );
        return actual.Count == expected.Count && expected.All( pair => actual.TryGetValue( pair.Key, out var bytes ) && bytes.SequenceEqual( pair.Value ) );
    }
}
