using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    private static async Task CheckStyleUndoAsync( EditingSession session, Dictionary<string, byte[]> before )
    {
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( await HistoryMatchesAsync( session.Project.After!, before ), "Undo did not restore all preceding book resources" );
    }
}
