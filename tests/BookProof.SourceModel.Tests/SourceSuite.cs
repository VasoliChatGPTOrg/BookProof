using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite : DocumentFixtures
{
    private static int OffsetOf( string source, string text ) => source.IndexOf( text, StringComparison.Ordinal );
}
