using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

public sealed record FindPanelResult( string Excerpt, string Location, object Target )
{
    public override string ToString() => Location + " · " + Excerpt;
}

public enum FindRepresentation
{
    Raw, Rendered
}

public sealed class FindPanel : ToolPanel
{
    private readonly TextBox _query;
    private readonly TextBox? _replacement;
    private readonly ComboBox _scope, _representation;
    private readonly MenuItem[] _options;
    private readonly Button _optionsButton, _previous, _next, _kept;
    private readonly TextBlock _status;
    private readonly Expander? _replacementTools;
    private readonly SuppressionScope _settingResults = new();

    public ListBox Results { get; }

    public FindPanelResult? Selected => Results.SelectedItem as FindPanelResult;

    public string Query
    {
        get => _query.Text ?? "";
        set => _query.Text = value;
    }

    public string Replacement => _replacement?.Text ?? "";

    public FindScope Scope => ( _scope.SelectedItem as ViewChoice<FindScope> )?.Value ?? FindScope.CurrentDocument;

    public bool Rendered => _representation.SelectedItem is ViewChoice<FindRepresentation> { Value: FindRepresentation.Rendered };

    public SourceSearchOptions Settings => new( _options[ 0 ].IsChecked, _options[ 1 ].IsChecked, _options[ 2 ].IsChecked );

    /// <summary>Presents search options in the UI catalog; Core keeps only their matching semantics.</summary>
    public static string DescribeSettings( SourceSearchOptions options ) => ControlsText.Format( NavigationText.FindSettingsDescription,
        options.MatchCase ? NavigationText.MatchCase : NavigationText.IgnoreCase,
        options.WholeWord ? NavigationText.WholeWord : NavigationText.AnyText,
        options.UseRegex ? NavigationText.DotNetRegex : NavigationText.LiteralMatching );

    public FindPanel( NameScope names, Func<string, string, string?, Button> command, Func<string, string, string, Button> icon, bool editable = true ) : base( names )
    {
        RowDefinitions = new( "Auto,Auto,*,Auto" );
        Classes.Add( StudioClasses.FindPanel );
        _scope = Named( "StudioFindScope",
            Choice( NavigationText.SearchTarget,
                new ViewChoice<FindScope>( FindScope.CurrentDocument, NavigationText.FindCurrentDocument ),
                new( FindScope.Revision, NavigationText.FindRevisionEpub ), new( FindScope.Changes, ControlsText.Changes ) ) );
        _representation = Named( "StudioFindRepresentation", Choice( NavigationText.SearchRepresentation,
            new ViewChoice<FindRepresentation>( FindRepresentation.Raw, NavigationText.FindRawSource ),
            new( FindRepresentation.Rendered, NavigationText.FindRenderedText ) ) );
        ToolTip.SetTip( _representation, NavigationText.RawSourceSearchesTagsAttributesAndExactSourceCharacters );
        _query = Named( "StudioFind", Field( NavigationText.Find2 ) );
        if ( editable )
        {
            _replacement = Named( "StudioReplace", Field( NavigationText.Replace ) );
            _replacement.Classes.Add( StudioClasses.FindField );
            ToolTip.SetTip( _replacement, NavigationText.ReplacementIsLiteralTextRegexCaptureContextSubstitutionsAre );
        }
        _query.Classes.Add( StudioClasses.FindField );
        _options =
        [
            .. new[]
            {
                ( "StudioFindMatchCase", NavigationText.MatchCase ),
                ( "StudioFindWholeWord", NavigationText.WholeWord ),
                ( "StudioFindRegex", NavigationText.RegularExpressionDotNet )
            }
                .Select( item => Named( item.Item1, new MenuItem
                {
                    Header = item.Item2,
                    ToggleType = MenuItemToggleType.CheckBox
                } ) )
        ];
        var menu = new ContextMenu();
        foreach ( var option in _options )
        {
            menu.Items.Add( option );
        }

        menu.Items.Add( new Separator() );
        menu.Items.Add( new MenuItem
        {
            Header = NavigationText.UnicodeNoAccentStrippingOrNormalization,
            IsEnabled = false
        } );
        _optionsButton = Named( "StudioFindOptions", new Button
        {
            Content = ControlsText.Options2,
            ContextMenu = menu,
            Classes = { StudioClasses.FindOptions }
        } );
        _optionsButton.Click += ( _, _ ) => OpenMenu( menu, _optionsButton );
        Describe( _optionsButton, NavigationText.FindOptions, ControlsText.Format( NavigationText.FindOptionsHelp, SourceSearch.RegexTimeout.TotalMilliseconds ) );
        _previous = icon( FindCommands.Previous, NavigationText.PreviousResult, "previous" );
        _next = icon( FindCommands.Next, NavigationText.NextResult, "next" );
        _kept = command( KeptSearchCommands.Kept, NavigationText.FindSavedSearches, null );
        Children.Add( Wrap( _query, _scope, _representation, _optionsButton, command( FindCommands.Run, NavigationText.Find, "search" ), _previous, _next,
            icon( KeptSearchCommands.Keep, NavigationText.FindSaveSearch, "pin" ), _kept ) );
        _status = Named( "StudioFindStatus", Announced( new TextBlock
        {
            Text = NavigationText.SelectASearchTargetAndEnterText,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } ) );
        Place( this, _status, 1 );
        Results = Named( "StudioFindResults", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<FindPanelResult>( ( hit, _ ) => ResultRow( hit ) )
        } );
        AutomationProperties.SetName( Results, NavigationText.FindResults );
        Place( this, Results, 2 );
        if ( _replacement is null )
            return;
        var undo = command( FindCommands.Undo, NavigationText.UndoReplacement, "undo" );
        undo.IsEnabled = false;
        _replacementTools = Named( "StudioReplacementTools",
            new Expander
            {
                Header = NavigationText.ReplacementTools,
                Content = Wrap( _replacement, command( FindCommands.Replace, NavigationText.PreviewReplace, "replace" ), command( FindCommands.ReplaceAll, NavigationText.PreviewReplaceAll, null ), undo )
            } );
        Place( this, _replacementTools, 3 );
    }

    public void Attach( Action changed, Action<string> execute )
    {
        _query.TextChanged += ( _, _ ) => changed();
        _scope.SelectionChanged += ( _, _ ) => _scope.AfterDropDownCloses( changed );
        _representation.SelectionChanged += ( _, _ ) => _representation.AfterDropDownCloses( changed );
        foreach ( var option in _options )
        {
            option.PropertyChanged += ( _, e ) =>
            {
                if ( e.Property == MenuItem.IsCheckedProperty )
                {
                    changed();
                }
            };
        }

        Results.SelectionChanged += ( _, _ ) =>
        {
            if ( !_settingResults.Suppressed )
            {
                execute( FindCommands.Selected );
            }
        };
        _query.KeyDown += ( _, e ) =>
        {
            if ( e.Key != Key.Enter )
                return;
            e.Handled = true;
            execute( FindCommands.Next );
        };
    }

    public void UpdateOptions() => _representation.IsEnabled = _optionsButton.IsEnabled = Scope != FindScope.Changes;

    public void FocusQuery() => _query.Focus();

    /// <summary>Searches the raw source of <paramref name="scope"/>, where tags and attribute values are visible.</summary>
    private void SearchRawSource( FindScope scope )
    {
        _scope.SelectedItem = _scope.Items.OfType<ViewChoice<FindScope>>().Single( choice => choice.Value == scope );
        _representation.SelectedItem = _representation.Items.OfType<ViewChoice<FindRepresentation>>().Single( choice => choice.Value == FindRepresentation.Raw );
    }

    /// <summary>Prepares a search of the whole Revision's raw source for <paramref name="query"/>, such as a file name in links.</summary>
    public void FocusRevisionSource( string query )
    {
        SearchRawSource( FindScope.Revision );
        Query = query;
        UpdateLayout();
        _query.Focus();
    }

    /// <summary>The search as it is entered, or null while there is nothing to search for.</summary>
    public KeptSearch? Search => Query.Length == 0 ? null : CurrentSearch;

    /// <summary>The complete Find state, including an intentionally empty query.</summary>
    public KeptSearch CurrentSearch => new( Scope, Rendered, Settings, Query );

    public void Show( KeptSearch search )
    {
        _scope.SelectedItem = _scope.Items.OfType<ViewChoice<FindScope>>().Single( choice => choice.Value == search.Scope );
        var representation = search.Rendered ? FindRepresentation.Rendered : FindRepresentation.Raw;
        _representation.SelectedItem = _representation.Items.OfType<ViewChoice<FindRepresentation>>().Single( choice => choice.Value == representation );
        _options[ 0 ].IsChecked = search.Settings.MatchCase;
        _options[ 1 ].IsChecked = search.Settings.WholeWord;
        _options[ 2 ].IsChecked = search.Settings.UseRegex;
        Query = search.Query;
    }

    /// <summary>Lists the saved searches, the last one first, each to run again or to remove.</summary>
    public void OpenKept( IReadOnlyList<KeptSearch> searches, Action<KeptSearch> show, Action<KeptSearch> forget )
    {
        UpdateLayout();
        MenuItem remove = new()
        {
            Header = NavigationText.FindRemoveSavedSearch,
            ItemsSource = Items( forget )
        };
        OpenMenu( new()
        {
            ItemsSource = ( Control[] ) [ .. Items( show ), new Separator(), remove ]
        }, _kept );
        return;

        MenuItem[] Items( Action<KeptSearch> choose ) => [ .. searches.Reverse().Select( search =>
        {
            // The query is text, so an underscore in it is not an access key.
            MenuItem item = new()
            {
                Header = Text( DescribeKept( search ), StudioClasses.FindKept )
            };
            Describe( item, DescribeKept( search ), DescribeSettings( search.Settings ) );
            item.Click += ( _, _ ) => choose( search );
            return item;
        } ) ];
    }

    private string DescribeKept( KeptSearch search ) => string.Join( " · ",
        search.Query,
        _scope.Items.OfType<ViewChoice<FindScope>>().Single( choice => choice.Value == search.Scope ).Caption,
        search.Rendered ? NavigationText.FindRenderedText : NavigationText.FindRawSource );

    public void FocusSource( bool replace )
    {
        SearchRawSource( FindScope.CurrentDocument );
        if ( replace && _replacementTools is not null )
        {
            _replacementTools.IsExpanded = true;
        }

        UpdateLayout();
        ( replace && _replacement is not null ? _replacement : _query ).Focus();
    }

    public void ShowResults( FindPanelResult[] results, string status, string? detail = null )
    {
        using ( _settingResults.Enter() )
        {
            Results.ItemsSource = results;
            Results.SelectedIndex = - 1;
        }
        _status.Text = status;
        AutomationProperties.SetName( _status, status );
        ToolTip.SetTip( _status, detail ?? status );
        _previous.IsEnabled = _next.IsEnabled = results.Length > 0;
    }

    public bool MoveSelection( int direction )
    {
        if ( Results.ItemCount == 0 )
            return false;
        using ( _settingResults.Enter() )
        {
            Results.SelectedIndex = Results.SelectedIndex < 0 ? direction < 0 ? Results.ItemCount - 1 : 0 : ( Results.SelectedIndex + direction + Results.ItemCount ) % Results.ItemCount;
        }
        return true;
    }

    private static Control ResultRow( FindPanelResult? hit )
    {
        if ( hit is null )
            return new TextBlock();
        var location = Text( hit.Location, StudioClasses.Muted );
        location.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip( location, hit.Location );
        var row = new StackPanel
        {
            Classes = { StudioClasses.FindResult },
            Children =
            {
                new TextBlock
                {
                    Text = hit.Excerpt,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                location
            }
        };
        AutomationProperties.SetName( row, hit.ToString() );
        ToolTip.SetTip( row, hit.ToString() );
        return row;
    }
}
