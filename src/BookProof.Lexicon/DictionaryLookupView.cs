using Avalonia.Controls;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Typography;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;
using static Vipl.BookProof.UI.Dialogs.DialogForms;

namespace Vipl.BookProof.Lexicon;

/// <summary>
/// Looks a word up in the imported dictionaries of its language (#440) and lists them with their attribution. The
/// look-up reads only those dictionaries and changes neither the book nor a draft; adding or removing a dictionary
/// closes the dialog with that request, and the window reopens it on the same word.
/// </summary>
public sealed class DictionaryLookupView : DialogView
{
    private readonly LexicalDictionaries _sources;
    private readonly TextBox _word, _language;
    private readonly ListBox _results, _dictionaries;
    private readonly TextBlock _status;

    private DictionaryLookupQuery Query => new( _word.Text, _language.Text );

    public DictionaryLookupView( DictionaryLookupRequest request )
    {
        _sources = request.Dictionaries;
        Title = DictionaryUiText.DictionaryLookupCommandTitle;
        Classes.Add( StudioClasses.DictionaryLookupDialog );
        _word = Forms.TextField( "DictionaryLookupWord", request.Word, DictionaryUiText.DictionaryLookupWord );
        _language = Forms.TextField( "DictionaryLookupLanguage", request.Language ?? "", ControlsText.Language );
        var find = Forms.ActionButton( "DictionaryLookupFind", DictionaryUiText.DictionaryLookupFind, LookUp );
        find.IsDefault = true;
        var query = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "DictionaryLookup.QueryColumns" ),
            Classes = { StudioClasses.DictionaryLookup }
        };
        Place( query, _word, 0 );
        Place( query, _language, 0, 1 );
        Place( query, find, 0, 2 );
        _status = Forms.Register( "DictionaryLookupStatus", WrappedText( "" ) );

        _results = Forms.WrappedList( "DictionaryLookupResults", DictionaryUiText.DictionaryLookupResults );
        _dictionaries = Forms.WrappedList( "DictionaryLookupDictionaries", DictionaryUiText.DictionaryLookupDictionaries );
        _dictionaries.ItemsSource = DictionaryLookupText.Sources( _sources )
            .Select( item => new DialogOption<string>( item.Path, item.Caption ) )
            .ToArray();
        var body = HeadedPanes( "DictionaryLookup.Columns", StudioClasses.DictionaryLookup, ( DictionaryUiText.DictionaryLookupResults, _results ), ( DictionaryUiText.DictionaryLookupDictionaries, _dictionaries ) );

        var close = Forms.ActionButton( "DictionaryLookupClose", ControlsText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        var add = Forms.ActionButton( "DictionaryLookupAdd", DictionaryUiText.DictionaryLookupAdd, () => Close( Query.Choose( DictionaryLookupAction.AddDictionary ) ) );
        var remove = Forms.ActionButton( "DictionaryLookupRemove", DictionaryUiText.DictionaryLookupRemove,
            () => Close( Query.Choose( DictionaryLookupAction.RemoveDictionary, ( _dictionaries.SelectedItem as DialogOption<string> )?.Value ) ) );
        remove.IsEnabled = false;
        // The online page is opened only by this button; typing or looking a word up sends nothing.
        var online = Forms.ActionButton( "DictionaryLookupOnline", DictionaryUiText.DictionaryLookupOnline, () => Close( Query.Choose( DictionaryLookupAction.OpenOnline ) ) );
        ToolTip.SetTip( online, DictionaryUiText.DictionaryLookupOnlineHelp );
        _word.WhenTextChanges( OfferOnline );
        _language.WhenTextChanges( OfferOnline );
        OfferOnline();
        _dictionaries.SelectionChanged += ( _, _ ) => remove.IsEnabled = _dictionaries.SelectedItem is not null;
        Content = ChoiceForm( [ DialogTitle( DictionaryUiText.DictionaryLookupCommandTitle ), WrappedText( DictionaryUiText.DictionaryLookupHelp ), query, _status ], body, close, add, remove, online );
        LookUp();
        return;

        void OfferOnline() => online.IsEnabled = Query.CanOpenOnline;
    }

    private void LookUp()
    {
        var ( status, articles ) = Query.LookUp( _sources, SerbianScript.OtherScript );
        _results.ItemsSource = articles;
        _status.Text = status;
        Describe( _status, status );
    }
}
