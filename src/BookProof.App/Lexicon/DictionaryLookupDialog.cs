using System.Net;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>The word and language the look-up opens with, and the imported dictionaries as they could be read.</summary>
internal sealed record DictionaryLookupRequest( string Word, string? Language, LexicalDictionaries Dictionaries );

internal enum DictionaryLookupAction
{
    AddDictionary, RemoveDictionary, OpenOnline
}

/// <summary>
/// What the look-up was closed with to change the list of dictionaries or to open the word's online page: the word
/// and language to come back to, and the information file of the dictionary to forget.
/// </summary>
internal sealed record DictionaryLookupChoice( DictionaryLookupAction Action, string Word, string? Language, string? Path = null );

/// <summary>The wording of look-up results, shared by the dialog and its checks.</summary>
internal static partial class DictionaryLookupText
{
    internal static string Status( LexicalLookupResult result ) => result.Status switch
    {
        LexicalLookupStatus.Found => UiText.Format( UiText.DictionaryLookupFound, result.Matches.Length, result.Word ),
        LexicalLookupStatus.NotFound => UiText.Format( UiText.DictionaryLookupNotFound, result.Word ),
        LexicalLookupStatus.NoDictionary => UiText.Format( UiText.DictionaryLookupNoDictionary, result.Language ?? UiText.DictionaryLookupNoLanguage ),
        _ => UiText.DictionaryLookupNoWord
    };

    /// <summary>An article with the dictionary it comes from, so every answer carries its attribution.</summary>
    internal static string Row( LexicalMatch match ) => UiText.Format( UiText.DictionaryLookupMatchRow,
        match.Entry.Headword,
        match.Dictionary.Name,
        match.Kind switch
        {
            LexicalMatchKind.Exact => UiText.DictionaryLookupMatchExact,
            LexicalMatchKind.CaseFolded => UiText.DictionaryLookupMatchCase,
            LexicalMatchKind.Inflected => UiText.DictionaryLookupMatchForm,
            _ => UiText.DictionaryLookupMatchScript
        },
        Article( match.Entry ) );

    /// <summary>The article as plain text: markup is shown as its text and never interpreted.</summary>
    internal static string Article( LexicalEntry entry ) => string.Join( "\n",
        entry.Parts
            .Select( part => part.Kind switch
            {
                LexicalTextKind.Plain => part.Text.Trim(),
                LexicalTextKind.Phonetic => "/" + part.Text.Trim() + "/",
                _ => WebUtility.HtmlDecode( Tag().Replace( part.Text, " " ) ).Trim()
            } )
            .Where( text => text.Length > 0 ) );

    internal static string Row( LexicalDictionaryInfo info ) => string.Join( "\n",
        new[]
        {
            UiText.Format( UiText.DictionaryLookupDictionaryRow, info.Name, info.Language ?? UiText.DictionaryLookupNoLanguage, info.WordCount ), info.Author, info.Description, info.Source
        }
            .Where( line => !string.IsNullOrWhiteSpace( line ) ) );

    internal static string Row( LexicalDictionarySource source, string reason ) => UiText.Format( UiText.DictionaryLookupUnavailableRow, source.Path, reason );

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tag();
}

/// <summary>
/// Looks a word up in the imported dictionaries of its language (#440) and lists them with their attribution. The
/// look-up reads only those dictionaries and changes neither the book nor a draft; adding or removing a dictionary
/// closes the dialog with that request, and the window reopens it on the same word.
/// </summary>
internal sealed class DictionaryLookupDialog : StudioDialog
{
    private readonly DictionaryLookupRequest _request;
    private readonly TextBox _word, _language;
    private readonly ListBox _results, _dictionaries;
    private readonly TextBlock _status;

    internal LexicalLookupResult? Result { get; private set; }

    internal DictionaryLookupDialog( DictionaryLookupRequest request )
    {
        _request = request;
        Title = UiText.DictionaryLookupCommandTitle;
        Classes.Add( "studio-dictionary-lookup-dialog" );
        _word = TextField( "DictionaryLookupWord", request.Word, UiText.DictionaryLookupWord );
        _language = TextField( "DictionaryLookupLanguage", request.Language ?? "", UiText.Language );
        var find = ActionButton( "DictionaryLookupFind", UiText.DictionaryLookupFind, LookUp );
        find.IsDefault = true;
        var query = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "DictionaryLookup.QueryColumns" ),
            Classes = { "studio-dictionary-lookup" }
        };
        Place( query, _word, 0 );
        Place( query, _language, 1 );
        Place( query, find, 2 );
        _status = Register( "DictionaryLookupStatus", WrappedText( "" ) );

        _results = WrappedList( "DictionaryLookupResults", UiText.DictionaryLookupResults );
        _dictionaries = WrappedList( "DictionaryLookupDictionaries", UiText.DictionaryLookupDictionaries );
        _dictionaries.ItemsSource = request.Dictionaries.Available
            .Select( dictionary => new DialogOption<string>( dictionary.Info.Source, DictionaryLookupText.Row( dictionary.Info ) ) )
            .Concat( request.Dictionaries.Unavailable.Select( missing => new DialogOption<string>( missing.Source.Path, DictionaryLookupText.Row( missing.Source, missing.Reason ) ) ) )
            .ToArray();
        var body = HeadedPanes( "DictionaryLookup.Columns", "studio-dictionary-lookup", ( UiText.DictionaryLookupResults, _results ), ( UiText.DictionaryLookupDictionaries, _dictionaries ) );

        var close = ActionButton( "DictionaryLookupClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        var add = ActionButton( "DictionaryLookupAdd", UiText.DictionaryLookupAdd, () => Close( Choice( DictionaryLookupAction.AddDictionary ) ) );
        var remove = ActionButton( "DictionaryLookupRemove", UiText.DictionaryLookupRemove,
            () => Close( Choice( DictionaryLookupAction.RemoveDictionary, ( _dictionaries.SelectedItem as DialogOption<string> )?.Value ) ) );
        remove.IsEnabled = false;
        // The online page is opened only by this button; typing or looking a word up sends nothing.
        var online = ActionButton( "DictionaryLookupOnline", UiText.DictionaryLookupOnline, () => Close( Choice( DictionaryLookupAction.OpenOnline ) ) );
        ToolTip.SetTip( online, UiText.DictionaryLookupOnlineHelp );
        void OfferOnline() => online.IsEnabled = OnlineLexicalLookup.Address( _word.Text, Language ) is not null;
        _word.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == TextBox.TextProperty )
            {
                OfferOnline();
            }
        };
        OfferOnline();
        _dictionaries.SelectionChanged += ( _, _ ) => remove.IsEnabled = _dictionaries.SelectedItem is not null;
        Content = ChoiceForm( [ DialogTitle( UiText.DictionaryLookupCommandTitle ), WrappedText( UiText.DictionaryLookupHelp ), query, _status ], body, close, add, remove, online );
        LookUp();
    }

    private string? Language => string.IsNullOrWhiteSpace( _language.Text ) ? null : _language.Text.Trim();

    private DictionaryLookupChoice Choice( DictionaryLookupAction action, string? path = null ) => new( action, _word.Text ?? "", Language, path );

    private void LookUp()
    {
        Result = LexicalLookup.Find( _request.Dictionaries.Available, _word.Text ?? "", Language );
        _results.ItemsSource = Result.Matches
            .Select( match => new DialogOption<LexicalMatch>( match, DictionaryLookupText.Row( match ) ) )
            .ToArray();
        _status.Text = DictionaryLookupText.Status( Result );
        Describe( _status, _status.Text );
    }
}
