using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Startup;

/// <summary>The feature modules compiled into this edition of Studio.</summary>
internal static class FullStudioModules
{
    internal static ImmutableArray<IBookProofModule> Modules { get; } =
    [
#if BOOKPROOF_LEXICON
        new Lexicon.DictionaryModule()
#endif
    ];
}
