using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Notes.Tests;

internal sealed partial class NotesSuite : BookFixtureSuite
{
    internal async Task<int> RunAsync()
    {
        await FootnoteEditing();
        await FootnoteRemovalChecks();
        await FootnoteNumberingChecks();
        await EndnoteChecks();
        await IndexEntryChecks();

        return Complete();
    }
}
