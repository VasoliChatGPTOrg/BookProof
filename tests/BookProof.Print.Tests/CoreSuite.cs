using Vipl.BookProof.PrintModel.TestFixtures;
using Vipl.BookProof.StyleEngine;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : PrintFixtureSuite
{
    // #643 and #690. Print validates generated indent classes with the same policy as StudioRuntime.
    static CoreSuite() => ManagedStyles.Register();
}
