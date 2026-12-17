using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite : Vipl.BookProof.TestFixtures.DocumentFixtures
{
    private static int OffsetOf( string source, string text ) => source.IndexOf( text, StringComparison.Ordinal );
}
