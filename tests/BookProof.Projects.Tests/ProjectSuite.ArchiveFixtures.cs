using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    // #650. Compare the original entry bytes independently of the project serializer.
    private static async Task<byte[]> ReadEntryAsync( ZipArchive archive, string name )
    {
        var token = TestContext.Current.CancellationToken;
        await using var stream = await archive.GetEntry( name )!.OpenAsync( cancellationToken: token );
        using var memory = new MemoryStream();
        await stream.CopyToAsync( memory, token );
        return memory.ToArray();
    }

    // The total of 1536 MiB comes from the imported source f19c93bd (no issue cited). #513 also requires that an entry delivers no more than it
    // declares. Project compatibility covers repeated and unsafe names (cb85e58d).
    [ Fact( DisplayName = "A project over its size limit or with an entry that is longer than it declares is refused and stays as it is" ) ]
    public async Task ArchiveLimits()
    {
        const uint gibibyte = 1024 * 1024 * 1024;
        await WithTemporaryProjectAsync( async path =>
        {
            Assert.Equal( ProjectsErrors.ProjectExceedsTheDecompressedSizeLimit, await RefusedAsync( ( "a.bin", [ 1 ], gibibyte ), ( "b.bin", [ 1 ], gibibyte ) ) );
            Assert.NotEmpty( await RefusedAsync( ( "project.json", new byte[ 1000 ], 10 ) ) );
            return;

            async Task<string> RefusedAsync( params ( string Name, byte[] Content, uint? Declared )[] entries )
            {
                var archive = await ArchiveAsync( entries );
                await File.WriteAllBytesAsync( path, archive, TestContext.Current.CancellationToken );
                var refusal = await RejectedArchiveAsync( path );
                Assert.Equal( archive, await File.ReadAllBytesAsync( path, TestContext.Current.CancellationToken ) );
                return refusal.Message;
            }
        } );
    }
}
