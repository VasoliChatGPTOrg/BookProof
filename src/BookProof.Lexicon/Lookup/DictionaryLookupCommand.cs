using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Typography;

namespace Vipl.BookProof.Lexicon;

/// <summary>Looks up the word at the caret or the first selected word in the imported dictionaries of its language (#440).</summary>
public sealed class DictionaryLookupCommand( LexicalDictionaryLibrary library, IDictionaryLookupDialogs dialogs ) : IStudioContentCommand
{
    public const string CommandId = "dictionary-lookup";

    public string Id => CommandId;

    public ContentCommandScope Scope => ContentCommandScope.All;

    public LexicalDictionaryLibrary Library { get; } = library;

    public Task ExecuteAsync( ContentCommandInvocation invocation )
    {
        var work = invocation.Work;
        DictionaryLookupHost host = new(
            () => work.IsCurrent && invocation.SourceIsCurrent(),
            request => dialogs.DictionaryLookupAsync( invocation.Host, request ),
            () => invocation.Host.PickAsync( DictionaryUiText.DictionaryLookupImportTitle, [ .. Library.FilePatterns ] ),
            invocation.Host.OpenAsync,
            invocation.PublishStatus );
        return DictionaryLookup.RunAtSelectionAsync( Library, host, invocation.Source, invocation.Anchor, invocation.Active, TypographyText.LanguageAt, work.Token );
    }
}
