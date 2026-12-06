namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string DictionaryLookupCommand = "dictionary-lookup";
    private const string StarDictPattern = "*" + StarDictDictionary.InfoExtension;

    internal LexicalDictionaryLibrary Lexicon => _runtime.Lexicon;

    internal IExternalLinks ExternalLinks => _runtime.ExternalLinks;

    private void RegisterDictionaryLookupCommand() => _commandRouter.Register( DictionaryLookupCommand, LookUpWordAsync, ContentSelectionUnavailable );

    /// <summary>
    /// Looks up the word at the caret, or the first selected word, in the imported dictionaries of its language (#440).
    /// The look-up only reads; the dialog is shown again after a dictionary is added or removed or the word's online page
    /// is opened, on the same word.
    /// </summary>
    private Task LookUpWordAsync() => RunContentDialogAsync( DictionaryLookupCommand,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var library = Lexicon;
        var word = await DescribeContentAsync( input, work, ( source, anchor, active, _ ) => LexicalLookup.WordInMarkup( source, anchor, active ) ).ConfigureAwait(false) ?? "";
        var language = await DescribeContentAsync( input, work, SourceTypography.LanguageAt ).ConfigureAwait(false);
        while ( work.IsCurrent && !_closed )
        {
            var dictionaries = await library.LoadAsync( work.Token ).ConfigureAwait(false);
            if ( await Dialogs.DictionaryLookupAsync( this, new( word, language, dictionaries ) ).ConfigureAwait(false) is not { } choice || _closed )
                return;
            ( word, language ) = ( choice.Word, choice.Language );
            GlobalStatus.Text = choice.Action switch
            {
                DictionaryLookupAction.RemoveDictionary => RemoveLexicalDictionary( library, choice.Path ),
                DictionaryLookupAction.OpenOnline => await OpenOnlineLookupAsync( word, language ).ConfigureAwait(false),
                _ => await AddLexicalDictionaryAsync( library, language, work.Token ).ConfigureAwait(false) ?? GlobalStatus.Text
            };
        }
    } );

    /// <summary>Opens the word's online page at the user's request; only the word and its language are in the address.</summary>
    private async Task<string> OpenOnlineLookupAsync( string word, string? language )
    {
        if ( OnlineLexicalLookup.Address( word, language ) is not { } address )
            return UiText.DictionaryLookupNoWord;
        return UiText.Format( await ExternalLinks.OpenAsync( TopLevel.GetTopLevel( this )!, address ).ConfigureAwait(false) ? UiText.DictionaryLookupOnlineOpened : UiText.DictionaryLookupOnlineFailed, address.Host );
    }

    private static string RemoveLexicalDictionary( LexicalDictionaryLibrary library, string? path )
        => path is not null && library.Remove( path ) ? UiText.Format( UiText.DictionaryLookupRemoved, path ) : UiText.DictionaryLookupNotSaved;

    /// <summary>Adds the chosen StarDict dictionary for <paramref name="language"/>; null when no file was chosen.</summary>
    private async Task<string?> AddLexicalDictionaryAsync( LexicalDictionaryLibrary library, string? language, CancellationToken cancellationToken )
    {
        if ( await Storage.PickAsync( StorageProvider, UiText.DictionaryLookupImportTitle, [ StarDictPattern ] ).ConfigureAwait(false) is not { } path )
            return null;
        try
        {
            return await library.AddAsync( path, language, cancellationToken ).ConfigureAwait(false) is { } info
                ? UiText.Format( UiText.DictionaryLookupAdded, info.Name, info.WordCount )
                : UiText.DictionaryLookupNotSaved;
        }
        catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
        {
            return UiText.Format( UiText.DictionaryLookupRefused, error.Message );
        }
    }
}
