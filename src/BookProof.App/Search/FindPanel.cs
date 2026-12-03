using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace Vipl.BookProof.App.Search;

internal sealed record FindPanelResult( string Excerpt, string Location, object Target )
{
    public override string ToString() => Location + " · " + Excerpt;
}

internal enum FindScope
{
    CurrentDocument, Revision, Changes,

    /// <summary>Every loaded book, the revision first; Search Everywhere uses it and the Find panel does not offer it.</summary>
    LoadedBooks
}

internal enum FindRepresentation
{
    Raw, Rendered
}

internal sealed class FindPanel : ToolPanel
{
    private readonly TextBox _query, _replacement;
    private readonly ComboBox _scope, _representation;
    private readonly MenuItem[] _options;
    private readonly Button _optionsButton, _previous, _next;
    private readonly TextBlock _status;
    private readonly Expander _replacementTools;
    private bool _settingResults;

    internal ListBox Results { get; }

    internal FindPanelResult? Selected => Results.SelectedItem as FindPanelResult;

    internal string Query
    {
        get => _query.Text ?? "";
        set => _query.Text = value;
    }

    internal string Replacement => _replacement.Text ?? "";

    internal FindScope Scope => ( _scope.SelectedItem as ViewChoice<FindScope> )?.Value ?? FindScope.CurrentDocument;

    internal bool Rendered => _representation.SelectedItem is ViewChoice<FindRepresentation> { Value: FindRepresentation.Rendered };

    internal SourceSearchOptions Settings => new( _options[ 0 ].IsChecked, _options[ 1 ].IsChecked, _options[ 2 ].IsChecked );

    /// <summary>Presents search options in the UI catalog; Core keeps only their matching semantics.</summary>
    internal static string DescribeSettings( SourceSearchOptions options ) => UiText.Format( UiText.FindSettingsDescription,
        options.MatchCase ? UiText.MatchCase : UiText.IgnoreCase,
        options.WholeWord ? UiText.WholeWord : UiText.AnyText,
        options.UseRegex ? UiText.DotNetRegex : UiText.LiteralMatching );

    internal FindPanel( NameScope names, Func<string, string, string?, Button> command, Func<string, string, string, Button> icon ) : base( names )
    {
        RowDefinitions = new( "Auto,Auto,*,Auto" );
        Classes.Add( "studio-find-panel" );
        _scope = Named( "StudioFindScope",
            Choice( UiText.SearchTarget,
                new ViewChoice<FindScope>( FindScope.CurrentDocument, UiText.FindCurrentDocument ),
                new( FindScope.Revision, UiText.FindRevisionEpub ), new( FindScope.Changes, UiText.Changes ) ) );
        _representation = Named( "StudioFindRepresentation", Choice( UiText.SearchRepresentation,
            new ViewChoice<FindRepresentation>( FindRepresentation.Raw, UiText.FindRawSource ),
            new( FindRepresentation.Rendered, UiText.FindRenderedText ) ) );
        ToolTip.SetTip( _representation, UiText.RawSourceSearchesTagsAttributesAndExactSourceCharacters );
        _query = Named( "StudioFind", Field( UiText.Find2 ) );
        _replacement = Named( "StudioReplace", Field( UiText.Replace ) );
        _query.Classes.Add( "studio-find-field" );
        _replacement.Classes.Add( "studio-find-field" );
        ToolTip.SetTip( _replacement, UiText.ReplacementIsLiteralTextRegexCaptureContextSubstitutionsAre );
        _options = new[]
        {
            ( "StudioFindMatchCase", UiText.MatchCase ),
            ( "StudioFindWholeWord", UiText.WholeWord ),
            ( "StudioFindRegex", UiText.RegularExpressionDotNet )
        }
            .Select( item => Named( item.Item1, new MenuItem
            {
                Header = item.Item2,
                ToggleType = MenuItemToggleType.CheckBox
            } ) ).ToArray();
        var menu = new ContextMenu();
        foreach ( var option in _options )
        {
            menu.Items.Add( option );
        }

        menu.Items.Add( new Separator() );
        menu.Items.Add( new MenuItem
        {
            Header = UiText.UnicodeNoAccentStrippingOrNormalization,
            IsEnabled = false
        } );
        _optionsButton = Named( "StudioFindOptions", new Button
        {
            Content = UiText.Options2,
            ContextMenu = menu,
            Classes = { "studio-find-options" }
        } );
        _optionsButton.Click += ( _, _ ) => menu.Open( _optionsButton );
        Describe( _optionsButton, UiText.FindOptions, UiText.Format( UiText.FindOptionsHelp, SourceSearch.RegexTimeout.TotalMilliseconds ) );
        _previous = icon( "find-previous", UiText.PreviousResult, "previous" );
        _next = icon( "find-next", UiText.NextResult, "next" );
        Children.Add( Wrap( _query, _scope, _representation, _optionsButton, command( "find-run", UiText.Find, "search" ), _previous, _next ) );
        _status = Named( "StudioFindStatus", new TextBlock
        {
            Text = UiText.SelectASearchTargetAndEnterText,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-muted" }
        } );
        Place( this, _status, 1 );
        Results = Named( "StudioFindResults", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<FindPanelResult>( ( hit, _ ) => ResultRow( hit ) )
        } );
        AutomationProperties.SetName( Results, UiText.FindResults );
        Place( this, Results, 2 );
        var undo = command( "undo-replacement", UiText.UndoReplacement, "undo" );
        undo.IsEnabled = false;
        _replacementTools = Named( "StudioReplacementTools",
            new Expander
            {
                Header = UiText.ReplacementTools,
                Content = Wrap( _replacement, command( "replace", UiText.PreviewReplace, "replace" ), command( "replace-all", UiText.PreviewReplaceAll, null ), undo )
            } );
        Place( this, _replacementTools, 3 );
    }

    internal void Attach( Action changed, Func<string, Task> execute )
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

        Results.SelectionChanged += async ( _, _ ) =>
        {
            if ( !_settingResults )
            {
                await execute( "find-selected" );
            }
        };
        _query.KeyDown += async ( _, e ) =>
        {
            if ( e.Key == Key.Enter )
            {
                e.Handled = true;
                await execute( "find-next" );
            }
        };
    }

    internal void UpdateOptions() => _representation.IsEnabled = _optionsButton.IsEnabled = Scope != FindScope.Changes;

    internal void FocusQuery() => _query.Focus();

    /// <summary>Searches the raw source of <paramref name="scope"/>, where tags and attribute values are visible.</summary>
    private void SearchRawSource( FindScope scope )
    {
        _scope.SelectedItem = _scope.Items.OfType<ViewChoice<FindScope>>().Single( choice => choice.Value == scope );
        _representation.SelectedItem = _representation.Items.OfType<ViewChoice<FindRepresentation>>().Single( choice => choice.Value == FindRepresentation.Raw );
    }

    /// <summary>Prepares a search of the whole Revision's raw source for <paramref name="query"/>, such as a file name in links.</summary>
    internal void FocusRevisionSource( string query )
    {
        SearchRawSource( FindScope.Revision );
        Query = query;
        UpdateLayout();
        _query.Focus();
    }

    internal void FocusSource( bool replace )
    {
        SearchRawSource( FindScope.CurrentDocument );
        if ( replace )
        {
            _replacementTools.IsExpanded = true;
        }

        UpdateLayout();
        ( replace ? _replacement : _query ).Focus();
    }

    internal void ShowResults( FindPanelResult[] results, string status, string? detail = null )
    {
        _settingResults = true;
        try
        {
            Results.ItemsSource = results;
            Results.SelectedIndex = - 1;
        }
        finally
        {
            _settingResults = false;
        }
        _status.Text = status;
        AutomationProperties.SetName( _status, status );
        ToolTip.SetTip( _status, detail ?? status );
        _previous.IsEnabled = _next.IsEnabled = results.Length > 0;
    }

    internal bool MoveSelection( int direction )
    {
        if ( Results.ItemCount == 0 )
            return false;
        _settingResults = true;
        try
        {
            Results.SelectedIndex = Results.SelectedIndex < 0 ? ( direction < 0 ? Results.ItemCount - 1 : 0 ) : ( Results.SelectedIndex + direction + Results.ItemCount ) % Results.ItemCount;
        }
        finally
        {
            _settingResults = false;
        }
        return true;
    }

    private static Control ResultRow( FindPanelResult? hit )
    {
        if ( hit is null )
            return new TextBlock();
        var location = Text( hit.Location, "muted" );
        location.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip( location, hit.Location );
        var row = new StackPanel
        {
            Classes = { "studio-find-result" },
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
