using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    private static readonly CompareOptions CharacterGranularity = new( Granularity: DiffGranularity.Character );
}
