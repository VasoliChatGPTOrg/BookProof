using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Preparation.Tests;

/// <summary>
/// The checks of the preparation domain, moved with it from the Core suite when the domain left Core (#649, owner direction
/// of 2026-12-15: a module owns the existing tests of its domain). Each check keeps the provenance it carried.
/// </summary>
public sealed partial class PreparationSuite : BookFixtureSuite
{
    // #667. The transform pipelines share the same refusal contract for partial and stale previews.
    private static void AssertChangeRefused( ITransformPreview preview, int change, string expected )
    {
        var refusal = Assert.Throws<BookOperationRefusedException>( () => preview.Accept( [ change ], ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( expected, refusal.Message );
    }

    private static async Task AssertInvalidDraftRefusedAsync( Func<Task> operation, SourceBuffer invalid, string broken )
    {
        var refusal = await Assert.ThrowsAsync<BookOperationRefusedException>( operation );
        Assert.Equal( ErrorText.Format( ProjectsErrors.FixOrDiscardTheInvalidDraftOf, invalid.Path ), refusal.Message );
        Assert.Equal( broken, invalid.Draft );
    }

    private static async Task AssertStalePreviewAsync<TOptions, TFinding>( EditingSession session, PreparationPreview<TOptions, TFinding> preview )
    {
        var refusal = await Assert.ThrowsAsync<BookOperationRefusedException>( () => preview.ApplyAsync( session, [ 1 ], ct: TestContext.Current.CancellationToken ) );
        Assert.Equal( ProjectsErrors.SourceTransformationChanged, refusal.Message );
    }

    // #585 and #598. Both formats exercise the real writer in a fresh directory, including refused writes.
    private static async Task WithExportDirectoryAsync( string prefix, Func<string, Task> check )
    {
        var directory = Directory.CreateTempSubdirectory( prefix );
        try
        {
            await check( directory.FullName );
        }
        finally
        {
            directory.Delete( true );
        }
    }
}
