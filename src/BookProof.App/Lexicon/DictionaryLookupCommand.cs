using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>Looks up the word at the caret or the first selected word in the imported dictionaries of its language (#440).</summary>
internal sealed class DictionaryLookupCommand( LexicalDictionaryLibrary library, IDictionaryLookupDialogs dialogs, IWorkspaceStorage storage,
    IExternalLinks externalLinks ) : IStudioContentCommand
{
    internal const string CommandId = "dictionary-lookup";
    private const string StarDictPattern = "*" + StarDictDictionary.InfoExtension;

    public string Id => CommandId;

    public ContentCommandScope Scope => ContentCommandScope.All;

    internal LexicalDictionaryLibrary Library { get; } = library;

    public Task ExecuteAsync( ContentCommandInvocation invocation )
    {
        var work = invocation.Work;
        DictionaryLookupHost host = new(
            () => work.IsCurrent && invocation.SourceIsCurrent(),
            request => dialogs.DictionaryLookupAsync( invocation.Owner, request ),
            () => storage.PickAsync( invocation.GetStorageProvider(), DictionaryUiText.DictionaryLookupImportTitle, [ StarDictPattern ] ),
            address => externalLinks.OpenAsync( invocation.Owner, address ),
            invocation.PublishStatus );
        return DictionaryLookup.RunAtSelectionAsync( Library, host, invocation.Source, invocation.Anchor, invocation.Active, SourceTypography.LanguageAt, work.Token );
    }
}
