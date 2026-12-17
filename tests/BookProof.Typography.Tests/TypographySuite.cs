using System.Xml;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Typography.Tests;

public sealed partial class TypographySuite : DocumentFixtures
{
    // #677. Keep the source fixture's two accepted refusal types without loading a project session.
    private static void SourceRejected( Action edit ) => Assert.True( Record.Exception( edit ) is InvalidDataException or XmlException );
}
