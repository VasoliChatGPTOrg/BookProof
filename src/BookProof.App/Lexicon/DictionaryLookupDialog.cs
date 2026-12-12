using Vipl.BookProof.Lexicon;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.App.Lexicon;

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

    private LexicalLookupResult? Result { get; set; }

    internal DictionaryLookupDialog( DictionaryLookupRequest request )
    {
        _request = request;
        Title = DictionaryUiText.DictionaryLookupCommandTitle;
        Classes.Add( StudioClasses.DictionaryLookupDialog );
        _word = TextField( "DictionaryLookupWord", request.Word, DictionaryUiText.DictionaryLookupWord );
        _language = TextField( "DictionaryLookupLanguage", request.Language ?? "", UiText.Language );
        var find = ActionButton( "DictionaryLookupFind", DictionaryUiText.DictionaryLookupFind, LookUp );
        find.IsDefault = true;
        var query = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "DictionaryLookup.QueryColumns" ),
            Classes = { StudioClasses.DictionaryLookup }
        };
        Place( query, _word, 0 );
        Place( query, _language, 0, 1 );
        Place( query, find, 0, 2 );
        _status = Register( "DictionaryLookupStatus", WrappedText( "" ) );

        _results = WrappedList( "DictionaryLookupResults", DictionaryUiText.DictionaryLookupResults );
        _dictionaries = WrappedList( "DictionaryLookupDictionaries", DictionaryUiText.DictionaryLookupDictionaries );
        _dictionaries.ItemsSource = request.Dictionaries.Available
            .Select( dictionary => new DialogOption<string>( dictionary.Info.Source, DictionaryLookupText.Row( dictionary.Info ) ) )
            .Concat( request.Dictionaries.Unavailable.Select( missing => new DialogOption<string>( missing.Source.Path, DictionaryLookupText.Row( missing.Source.Path, missing.Reason ) ) ) )
            .ToArray();
        var body = HeadedPanes( "DictionaryLookup.Columns", StudioClasses.DictionaryLookup, ( DictionaryUiText.DictionaryLookupResults, _results ), ( DictionaryUiText.DictionaryLookupDictionaries, _dictionaries ) );

        var close = ActionButton( "DictionaryLookupClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        var add = ActionButton( "DictionaryLookupAdd", DictionaryUiText.DictionaryLookupAdd, () => Close( Choice( DictionaryLookupAction.AddDictionary ) ) );
        var remove = ActionButton( "DictionaryLookupRemove", DictionaryUiText.DictionaryLookupRemove,
            () => Close( Choice( DictionaryLookupAction.RemoveDictionary, ( _dictionaries.SelectedItem as DialogOption<string> )?.Value ) ) );
        remove.IsEnabled = false;
        // The online page is opened only by this button; typing or looking a word up sends nothing.
        var online = ActionButton( "DictionaryLookupOnline", DictionaryUiText.DictionaryLookupOnline, () => Close( Choice( DictionaryLookupAction.OpenOnline ) ) );
        ToolTip.SetTip( online, DictionaryUiText.DictionaryLookupOnlineHelp );
        _word.WhenTextChanges( OfferOnline );
        OfferOnline();
        _dictionaries.SelectionChanged += ( _, _ ) => remove.IsEnabled = _dictionaries.SelectedItem is not null;
        Content = ChoiceForm( [ DialogTitle( DictionaryUiText.DictionaryLookupCommandTitle ), WrappedText( DictionaryUiText.DictionaryLookupHelp ), query, _status ], body, close, add, remove, online );
        LookUp();
        return;
        void OfferOnline() => online.IsEnabled = OnlineLexicalLookup.Address( _word.Text, Language ) is not null;
    }

    private string? Language => string.IsNullOrWhiteSpace( _language.Text ) ? null : _language.Text.Trim();

    private DictionaryLookupChoice Choice( DictionaryLookupAction action, string? path = null ) => new( action, _word.Text ?? "", Language, path );

    private void LookUp()
    {
        Result = LexicalLookup.Find( _request.Dictionaries.Available, _word.Text ?? "", Language, SerbianScript.OtherScript );
        _results.ItemsSource = Result.Matches
            .Select( match => new DialogOption<LexicalMatch>( match, DictionaryLookupText.Row( match ) ) )
            .ToArray();
        _status.Text = DictionaryLookupText.Status( Result );
        Describe( _status, _status.Text );
    }
}
