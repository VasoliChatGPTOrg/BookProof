using Vipl.BookProof.Modules;
#if BOOKPROOF_LEXICON
using Vipl.BookProof.App.Lexicon;
#endif

namespace Vipl.BookProof.App.Startup;

/// <summary>The feature modules compiled into this edition of Studio.</summary>
internal static class FullStudioModules
{
    internal static ImmutableArray<IBookProofModule> Modules { get; } =
    [
#if BOOKPROOF_LEXICON
        new DictionaryModule(),
#endif
#if BOOKPROOF_REFERENCES
        new ReferencesModule(),
#endif
#if BOOKPROOF_ZOTERO
        new ZoteroModule(),
#endif
    ];
}
