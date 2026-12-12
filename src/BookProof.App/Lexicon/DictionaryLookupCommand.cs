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

    public async Task ExecuteAsync( ContentCommandInvocation invocation )
    {
        var work = invocation.Work;
        var ( word, language ) = await Task.Run( () =>
        {
            var hit = LexicalLookup.LocateInMarkup( invocation.Source, invocation.Anchor, invocation.Active );
            var anchor = hit?.SourceOffset ?? invocation.Anchor;
            var active = hit?.SourceOffset ?? invocation.Active;
            return ( hit?.Word ?? "", SourceTypography.LanguageAt( invocation.Source, anchor, active, work.Token ) );
        },
            work.Token );

        DictionaryLookupHost host = new(
            () => work.IsCurrent && invocation.SourceIsCurrent(),
            request => dialogs.DictionaryLookupAsync( invocation.Owner, request ),
            () => storage.PickAsync( invocation.GetStorageProvider(), DictionaryUiText.DictionaryLookupImportTitle, [ StarDictPattern ] ),
            address => externalLinks.OpenAsync( invocation.Owner, address ),
            invocation.PublishStatus );
        await DictionaryLookup.RunAsync( Library, host, word, language, work.Token );
    }
}
