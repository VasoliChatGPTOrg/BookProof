using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Vipl.BookProof.Lexicon.Localization;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Typography;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Lexicon;

/// <summary>
/// The word and language to look up in the imported dictionaries, the range of the book a mark or a note is for, which is missing beside no word, and
/// whether the reader goes on in the popup or in the text.
/// </summary>
public sealed record DictionaryPopupRequest( string Word, string? Language, LexicalDictionaries Dictionaries, ( int Start, int End )? Passage, bool TakesFocus );

/// <summary>
/// A word of the text in the dictionaries of its language, shown beside the word (#440). It reads only the imported dictionaries. Its marks and notes are
/// the ordinary annotations of the book, and the word leaves the computer only when the reader opens its online page.
/// </summary>
public sealed class DictionaryPopupView : DialogView
{
    private readonly DictionaryPopupRequest _request;
    private readonly IAnchoredContentCommandHost _host;
    private readonly TextBox _word;
    private readonly TextBlock _status;
    private readonly StackPanel _articles;
    private readonly Grid _query;
    private readonly ScrollViewer _page;
    private readonly Button _online;
    private readonly Button _manage;
    private readonly Button[] _marks;

    private DictionaryLookupQuery Query => new( _word.Text, _request.Language );

    /// <param name="request">What the reader asked for.</param>
    /// <param name="host">Runs the commands and opens the online page the popup offers.</param>
    /// <param name="publishStatus">Tells the reader what became of the online page after the popup has closed.</param>
    public DictionaryPopupView( DictionaryPopupRequest request, IAnchoredContentCommandHost host, Action<string> publishStatus )
    {
        ( _request, _host ) = ( request, host );
        Title = DictionaryUiText.DictionaryPopupTitle;
        Classes.Add( StudioClasses.DictionaryPopup );
        AutomationProperties.SetName( this, Title );

        _word = Forms.TextField( "DictionaryPopupWord", request.Word, DictionaryUiText.DictionaryLookupWord );
        _word.KeyDown += ( _, args ) =>
        {
            if ( args.Key != Key.Enter )
                return;
            LookUp();
            args.Handled = true;
        };
        // The popup can open without the focus, so its answer is announced.
        _status = Forms.Register( "DictionaryPopupStatus", WrappedText( "" ) );
        AutomationProperties.SetLiveSetting( _status, AutomationLiveSetting.Polite );
        _articles = Forms.Register( "DictionaryPopupArticles", new StackPanel
        {
            Classes = { StudioClasses.DictionaryPopup }
        } );

        // Reading contributes both annotations; an edition without it offers neither.
        _marks = request.Passage is null ? [] :
        [
            .. Mark( "DictionaryPopupHighlight", DictionaryUiText.DictionaryPopupHighlight, "annotate-highlight" ),
            .. Mark( "DictionaryPopupNote", DictionaryUiText.DictionaryPopupNote, "annotate-note" )
        ];
        _online = Action( "DictionaryPopupOnline", DictionaryUiText.DictionaryLookupOnline, () => Events.Start( () => OpenOnlineAsync( publishStatus ) ) );
        ToolTip.SetTip( _online, DictionaryUiText.DictionaryLookupOnlineHelp );
        _manage = Action( "DictionaryPopupManage", DictionaryUiText.DictionaryPopupManage, () => Run( DictionaryLookupCommand.CommandId, request.Passage ) );
        var privacy = WrappedText( DictionaryUiText.DictionaryPopupPrivacy );
        privacy.Classes.Add( StudioClasses.Muted );

        _query = InColumns( "DictionaryPopup.QueryColumns", _word, Action( "DictionaryPopupFind", DictionaryUiText.DictionaryLookupFind, LookUp ) );
        Grid layout = new()
        {
            RowDefinitions = new( "Auto,Auto,Auto,Auto,*,Auto,Auto,Auto" ),
            Classes = { StudioClasses.DictionaryPopup }
        };
        Place( layout, InColumns( "DictionaryPopup.HeadColumns", Glyph( "dictionary" ), Text( Title, StudioClasses.Strong ), CloseButton() ), 0 );
        Place( layout, new Separator(), 1 );
        Place( layout, _query, 2 );
        Place( layout, _status, 3 );
        Place( layout, new ScrollViewer
        {
            Content = _articles
        }, 4 );
        Place( layout, Wrap( [ .. _marks, _online, _manage ] ), 5 );
        Place( layout, new Separator(), 6 );
        Place( layout, privacy, 7 );
        _page = Forms.Register( "DictionaryPopupPage", new ScrollViewer
        {
            Content = layout
        } );
        Content = _page;
        LookUp();
        _word.WhenTextChanges( () => _online.IsEnabled = Query.CanOpenOnline );
        SizeChanged += ( _, _ ) => ShowAnswer();
        Opened += ( _, _ ) =>
        {
            if ( !request.TakesFocus )
                return;
            _word.Focus();
            _word.SelectAll();
        };
    }

    /// <summary>
    /// The articles scroll between the query and the actions. A room too low for that, such as the one above the keyboard of a phone on its side, scrolls the
    /// whole popup.
    /// </summary>
    protected override Size MeasureOverride( Size availableSize )
    {
        var low = availableSize.Height < StudioLayout.Number( "DictionaryPopup.ScrollBelow", this );
        _page.VerticalScrollBarVisibility = low ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        return base.MeasureOverride( availableSize );
    }

    /// <summary>A popup that scrolls starts at the query, so the lines it has go to the answer.</summary>
    private void ShowAnswer()
    {
        UpdateLayout();
        _page.Offset = new( 0, _query.Bounds.Top );
    }

    private static Grid InColumns( string columns, params Control[] controls )
    {
        Grid row = new()
        {
            ColumnDefinitions = StudioLayout.Columns( columns ),
            Classes = { StudioClasses.DictionaryPopup }
        };
        for ( var column = 0; column < controls.Length; column ++ )
        {
            Place( row, controls[ column ], 0, column );
        }
        return row;
    }

    private Button Action( string name, string label, Action run )
    {
        var button = Forms.ActionButton( name, label, run );
        button.Classes.Add( StudioClasses.Outline );
        return button;
    }

    private Button CloseButton()
    {
        var close = Forms.ActionButton( "DictionaryPopupClose", ControlsText.CloseDialog, () => Close() );
        close.Content = Glyph( "close" );
        close.Classes.AddRange( [ StudioClasses.Command, StudioClasses.IconCommand ] );
        ToolTip.SetTip( close, ControlsText.CloseDialog );
        return close;
    }

    private IEnumerable<Button> Mark( string name, string label, string command ) =>
        _host.Offers( command ) ? [ Action( name, label, () => Run( command, _request.Passage ) ) ] : [];

    /// <summary>The command takes the place of the popup.</summary>
    private void Run( string command, ( int Start, int End )? range )
    {
        Close();
        _host.Start( command, range );
    }

    private void LookUp()
    {
        var result = Query.Find( _request.Dictionaries, SerbianScript.OtherScript );
        string[] unreadable = [ .. DictionaryLookupText.Unreadable( _request.Dictionaries, _request.Language ) ];
        _status.Text = string.Join( Environment.NewLine, unreadable.Prepend( DictionaryLookupText.Status( result ) ) );
        _articles.Children.Clear();
        _articles.Children.AddRange( result.Matches.Select( Article ) );
        _online.IsEnabled = Query.CanOpenOnline;
        // The settings help where a dictionary is missing or cannot be read.
        _manage.IsVisible = result.Status == LexicalLookupStatus.NoDictionary || unreadable.Length + result.Failures.Length > 0;
        // Another word than the one of the text has no place that a mark could be for.
        foreach ( var mark in _marks )
        {
            mark.IsVisible = result.Word == _request.Word;
        }
        ShowAnswer();
    }

    /// <summary>One answer with its headword as the dictionary spells it, where it comes from and its text, which can be copied.</summary>
    private static StackPanel Article( LexicalMatch match )
    {
        var headword = WrappedText( match.Entry.Headword );
        headword.Classes.Add( StudioClasses.Strong );
        var origin = WrappedText( DictionaryLookupText.Origin( match ) );
        origin.Classes.Add( StudioClasses.Muted );
        SelectableTextBlock article = new()
        {
            Text = DictionaryLookupText.Article( match.Entry ),
            TextWrapping = TextWrapping.Wrap
        };
        return new()
        {
            Classes = { StudioClasses.DictionaryArticle },
            Children = { headword, origin, article }
        };
    }

    private async Task OpenOnlineAsync( Action<string> publishStatus )
    {
        var status = await DictionaryLookup.OpenOnlineAsync( _host.OpenAsync, _word.Text ?? "", _request.Language );
        publishStatus( status );
        if ( !IsClosed )
        {
            _status.Text = status;
        }
    }
}
