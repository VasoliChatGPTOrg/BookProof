using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Startup;

/// <summary>The feature modules included in the current Full product composition.</summary>
internal static class FullStudioModules
{
    internal static ImmutableArray<IBookProofModule> Modules { get; } = [ new DictionaryModule() ];
}
