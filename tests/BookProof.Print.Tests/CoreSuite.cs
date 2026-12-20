using Vipl.BookProof.StyleEngine;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : BookFixtureSuite
{
    // #643 and #690. Print validates generated indent classes with the same policy as StudioRuntime.
    static CoreSuite() => ManagedStyles.Register();
}
