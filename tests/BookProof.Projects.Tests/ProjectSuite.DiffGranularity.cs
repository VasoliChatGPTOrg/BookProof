using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    private static readonly CompareOptions CharacterGranularity = new( Granularity: DiffGranularity.Character );
}
