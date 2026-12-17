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
}
