using Vipl.BookProof.Lexicon;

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
        while ( Current() )
        {
            var dictionaries = await Library.LoadAsync( work.Token );
            if ( !Current() || await dialogs.DictionaryLookupAsync( invocation.Owner, new( word, language, dictionaries ) ) is not { } choice || !Current() )
                return;

            ( word, language ) = ( choice.Word, choice.Language );
            var status = choice.Action switch
            {
                DictionaryLookupAction.RemoveDictionary => RemoveDictionary( choice.Path ),
                DictionaryLookupAction.OpenOnline => await OpenOnlineLookupAsync( invocation.Owner, word, language ),
                _ => await AddDictionaryAsync( invocation, language )
            };
            if ( status is not null && Current() )
            {
                invocation.PublishStatus( status );
            }
        }
        return;

        bool Current() => work.IsCurrent && invocation.SourceIsCurrent();
    }

    /// <summary>Opens the word's online page at the user's request; only the word and its language are in the address.</summary>
    private async Task<string> OpenOnlineLookupAsync( Window owner, string word, string? language ) =>
        OnlineLexicalLookup.Address( word, language ) is { } address
            ? UiText.Format( await externalLinks.OpenAsync( owner, address ) ? DictionaryUiText.DictionaryLookupOnlineOpened : DictionaryUiText.DictionaryLookupOnlineFailed, address.Host )
            : DictionaryUiText.DictionaryLookupNoWord;

    private string RemoveDictionary( string? path ) =>
        path is not null && Library.Remove( path ) ? UiText.Format( DictionaryUiText.DictionaryLookupRemoved, path ) : DictionaryUiText.DictionaryLookupNotSaved;

    /// <summary>Adds the chosen StarDict dictionary for <paramref name="language"/>; null when no file was chosen.</summary>
    private async Task<string?> AddDictionaryAsync( ContentCommandInvocation invocation, string? language )
    {
        if ( await storage.PickAsync( invocation.GetStorageProvider(), DictionaryUiText.DictionaryLookupImportTitle, [ StarDictPattern ] ) is not { } path ||
            !invocation.Work.IsCurrent || !invocation.SourceIsCurrent() )
            return null;
        try
        {
            return await Library.AddAsync( path, language, invocation.Work.Token ) is { } info
                ? UiText.Format( DictionaryUiText.DictionaryLookupAdded, info.Name, info.WordCount )
                : DictionaryUiText.DictionaryLookupNotSaved;
        }
        catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
        {
            return UiText.Format( DictionaryUiText.DictionaryLookupRefused, error.Message );
        }
    }
}
