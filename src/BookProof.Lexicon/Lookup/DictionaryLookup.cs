using Vipl.BookProof.BookModel.Localization;
using System.Globalization;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon;

/// <summary>The word and language the look-up opens with, and the imported dictionaries as they could be read.</summary>
public sealed record DictionaryLookupRequest( string Word, string? Language, LexicalDictionaries Dictionaries );

public enum DictionaryLookupAction
{
    AddDictionary, RemoveDictionary, OpenOnline
}

/// <summary>
/// What the look-up was closed with to change the list of dictionaries or to open the word's online page: the word
/// and language to come back to, and the information file of the dictionary to forget.
/// </summary>
public sealed record DictionaryLookupChoice( DictionaryLookupAction Action, string Word, string? Language, string? Path = null );

/// <summary>Interactions supplied by the current workspace for one dictionary command.</summary>
public sealed record DictionaryLookupHost(
    Func<bool> IsCurrent,
    Func<DictionaryLookupRequest, Task<DictionaryLookupChoice?>> ChooseAsync,
    Func<Task<string?>> PickDictionaryAsync,
    Func<Uri, Task<bool>> OpenAsync,
    Action<string> PublishStatus );

/// <summary>Runs the offline lookup and the actions explicitly requested by the reader (#440).</summary>
public static class DictionaryLookup
{
    /// <summary>Resolve the language at the visible word's original position, or at the selection when it has no word.</summary>
    public static async Task RunAtSelectionAsync( LexicalDictionaryLibrary library, DictionaryLookupHost host,
        string source, int anchor, int active, Func<string, int, int, CancellationToken, string?> languageAt, CancellationToken cancellationToken )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( host );
        ArgumentNullException.ThrowIfNull( source );
        ArgumentNullException.ThrowIfNull( languageAt );
        cancellationToken.ThrowIfCancellationRequested();
        if ( !host.IsCurrent() )
            return;

        var ( word, language ) = await ReadPlaceAsync( source, anchor, active, languageAt, cancellationToken );
        await RunAsync( library, host, word?.Word ?? "", language, cancellationToken );
    }

    /// <summary>The word at a selection and the language of its place, or of the selection when it has no word.</summary>
    internal static Task<( LexicalWord? Word, string? Language )> ReadPlaceAsync( string source, int anchor, int active,
        Func<string, int, int, CancellationToken, string?> languageAt, CancellationToken cancellationToken )
    {
        return Task.Run( Read, cancellationToken );

        ( LexicalWord? Word, string? Language ) Read()
        {
            var word = LexicalLookup.LocateWord( source, anchor, active, cancellationToken );
            cancellationToken.ThrowIfCancellationRequested();
            return ( word, languageAt( source, word?.Start ?? anchor, word?.Start ?? active, cancellationToken ) );
        }
    }

    public static async Task RunAsync( LexicalDictionaryLibrary library, DictionaryLookupHost host, string word, string? language, CancellationToken cancellationToken )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( host );
        while ( host.IsCurrent() )
        {
            var dictionaries = await library.LoadAsync( cancellationToken );
            if ( !host.IsCurrent() || await host.ChooseAsync( new( word, language, dictionaries ) ) is not { } choice || !host.IsCurrent() )
                return;

            cancellationToken.ThrowIfCancellationRequested();
            ( word, language ) = ( choice.Word, choice.Language );
            var status = choice.Action switch
            {
                DictionaryLookupAction.RemoveDictionary => Remove( library, dictionaries, choice.Path ),
                DictionaryLookupAction.OpenOnline => await OpenOnlineAsync( host.OpenAsync, word, language ),
                DictionaryLookupAction.AddDictionary => await AddAsync( library, host, dictionaries, language, cancellationToken ),
                _ => throw new InvalidOperationException()
            };
            if ( status is not null && host.IsCurrent() && !cancellationToken.IsCancellationRequested )
            {
                host.PublishStatus( status );
            }
        }
    }

    /// <summary>Opens the word's online page at the reader's request and says what became of it.</summary>
    internal static async Task<string> OpenOnlineAsync( Func<Uri, Task<bool>> openAsync, string word, string? language )
    {
        if ( OnlineLexicalLookup.Address( word, language ) is not { } address )
            return DictionaryUiText.DictionaryLookupNoWord;
        var template = await openAsync( address ) ? DictionaryUiText.DictionaryLookupOnlineOpened : DictionaryUiText.DictionaryLookupOnlineFailed;
        return string.Format( CultureInfo.CurrentCulture, template, address.Host );
    }

    private static string Remove( LexicalDictionaryLibrary library, LexicalDictionaries displayed, string? path ) =>
        library.Remove( path, displayed ) switch
        {
            DictionaryEdit.Saved => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupRemoved, path ),
            DictionaryEdit.SourceChanged => DictionaryUiText.DictionaryLookupSourceChanged,
            _ => DictionaryUiText.DictionaryLookupNotSaved
        };

    private static async Task<string?> AddAsync( LexicalDictionaryLibrary library, DictionaryLookupHost host,
        LexicalDictionaries displayed, string? language, CancellationToken cancellationToken )
    {
        if ( await host.PickDictionaryAsync() is not { } path || !host.IsCurrent() )
            return null;
        try
        {
            var ( result, info ) = await library.AddAsync( path, language, displayed.Assignments, host.IsCurrent, cancellationToken );
            return result switch
            {
                DictionaryEdit.Saved => string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupAdded, info.Name, info.WordCount ),
                DictionaryEdit.SourceChanged => DictionaryUiText.DictionaryLookupSourceChanged,
                _ => DictionaryUiText.DictionaryLookupNotSaved
            };
        }
        catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
        {
            return string.Format( CultureInfo.CurrentCulture, DictionaryUiText.DictionaryLookupRefused, FailureReason.Of( error ) );
        }
    }
}
