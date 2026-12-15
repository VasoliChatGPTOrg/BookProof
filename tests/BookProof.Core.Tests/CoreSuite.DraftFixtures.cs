namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static async Task CheckStyleUndoAsync( EditingSession session, Dictionary<string, byte[]> before )
    {
        await session.UndoAsync();
        Check( await HistoryMatchesAsync( session.Project.After!, before ), "Undo did not restore all preceding book resources" );
    }
}
