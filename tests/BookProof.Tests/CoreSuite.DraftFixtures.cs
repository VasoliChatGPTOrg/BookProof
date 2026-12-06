namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static SourceBuffer ReplaceRevisionDraftText( EditingSession session, string path, string before, string after )
    {
        var buffer = session.Open( BookSide.Revision, path );
        session.UpdateDraft( buffer, buffer.Draft.Replace( before, after, StringComparison.Ordinal ) );
        return buffer;
    }

    private static async Task CheckStyleUndoAsync( EditingSession session, Dictionary<string, byte[]> before )
    {
        await session.UndoAsync().ConfigureAwait( false );
        Check( await HistoryMatchesAsync( session.Project.After!, before ).ConfigureAwait( false ), "Undo did not restore all preceding book resources" );
    }
}
