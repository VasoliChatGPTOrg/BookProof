using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed record FindPanelResult( string Excerpt, string Location, object Target )
{
    public override string ToString( )=>Location + " · " + Excerpt;
}

internal sealed class FindPanel:ToolPanel
{
    private readonly TextBox _query, _replacement;
    private readonly ComboBox _scope, _representation;
    private readonly MenuItem[ ] _options;
    private readonly Button _optionsButton, _previous, _next;
    private readonly TextBlock _status;
    private readonly Expander _replacementTools;
    private bool _settingResults;
    internal ListBox Results
    {
        get;
    }
    internal FindPanelResult? Selected=>Results.SelectedItem as FindPanelResult;
    internal string Query
    {
        get=>_query.Text ?? ""; set=>_query.Text = value;
    }
    internal string Replacement=>_replacement.Text ?? "";
    internal int Scope=>_scope.SelectedIndex;
    internal bool Rendered=>_representation.SelectedIndex == 1;
    internal SourceSearchOptions Settings=>new( _options[ 0 ].IsChecked, _options[ 1 ].IsChecked, _options[ 2 ].IsChecked );

    internal FindPanel( NameScope names, Func<string, string, string?, Button> command, Func<string, string, string, Button> icon ):base( names )
    {
        RowDefinitions = new( "Auto,Auto,*,Auto" );
        Margin = new Thickness( 8 );
        _scope = Named( "StudioFindScope", new ComboBox
        {
            ItemsSource = new[ ]
            {
                "Current document",
                "Revision EPUB",
                "Changes"
            },
            SelectedIndex = 0,
            Width = 155
        } );
        AutomationProperties.SetName( _scope, "Search target" );
        _representation = Named( "StudioFindRepresentation", new ComboBox
        {
            ItemsSource = new[ ]
            {
                "Raw source",
                "Rendered text"
            },
            SelectedIndex = 0,
            Width = 140
        } );
        AutomationProperties.SetName( _representation, "Search representation" );
        ToolTip.SetTip( _representation, "Raw source searches tags, attributes and exact source characters. Rendered text searches the visible proofreading projection, excluding hidden text, tags, scripts, page/ref labels; source navigation can include intervening markup." );
        _query = Named( "StudioFind", Field( "Find…", 170 ) );
        _replacement = Named( "StudioReplace", Field( "Replace…", 170 ) );
        ToolTip.SetTip( _replacement, "Replacement is literal text. Regex capture/context substitutions are unsupported. Rendered replacement preserves inline structure and escapes inserted text; raw source must remain valid XHTML." );
        _options = new[ ]
        {
            ( "StudioFindMatchCase", "Match case" ),
            ( "StudioFindWholeWord", "Whole word" ),
            ( "StudioFindRegex", "Regular expression (.NET)" )
        }
            .Select( item=>Named( item.Item1, new MenuItem
            {
                Header = item.Item2,
                ToggleType = MenuItemToggleType.CheckBox
            } ) ).ToArray( );
        var menu = new ContextMenu( );
        foreach ( var option in _options )
        {
            menu.Items.Add( option );
        }

        menu.Items.Add( new Separator( ) );
        menu.Items.Add( new MenuItem
        {
            Header = "Unicode · no accent stripping or normalization",
            IsEnabled = false
        } );
        _optionsButton = Named( "StudioFindOptions", new Button
        {
            Content = "Options",
            ContextMenu = menu,
            MinHeight = 27,
            Padding = new Thickness( 6, 3 )
        } );
        _optionsButton.Click += ( _, _ )=>menu.Open( _optionsButton );
        var help = "Literal matching preserves exact Unicode characters. Whole word uses Unicode letters, marks, numbers and underscore as word characters. Regex uses culture-invariant .NET UTF-16 matching with multiline anchors, no implicit single-line dot, and a 250 ms timeout. No accent stripping or normalization is performed. Changes uses its own case-insensitive excerpt filter.";
        Describe( _optionsButton, "Find options", help );
        _previous = icon( "find-previous", "Previous result", "previous" );
        _next = icon( "find-next", "Next result", "next" );
        Children.Add( Wrap( _query, _scope, _representation, _optionsButton, command( "find-run", "Find", "search" ), _previous, _next ) );
        _status = Named( "StudioFindStatus", new TextBlock
        {
            Text = "Select a search target and enter text.",
            TextWrapping = TextWrapping.Wrap,
            Classes =
            {
                "studio-muted"
            }
        } );
        Place( this, _status, 1 );
        Results = Named( "StudioFindResults", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<FindPanelResult>( ( hit, _ )=>ResultRow( hit ) )
        } );
        AutomationProperties.SetName( Results, "Find results" );
        Place( this, Results, 2 );
        var undo = command( "undo-replacement", "Undo replacement", "undo" );
        undo.IsEnabled = false;
        _replacementTools = Named( "StudioReplacementTools", new Expander
        {
            Header = "Replacement tools",
            Content = Wrap( _replacement, command( "replace", "Preview replace", "replace" ), command( "replace-all", "Preview replace all", null ), undo )
        } );
        Place( this, _replacementTools, 3 );
    }

    internal void Attach( Action changed, Func<string, Task> execute )
    {
        _query.TextChanged += ( _, _ )=>changed( );
        _scope.SelectionChanged += ( _, _ )=>changed( );
        _representation.SelectionChanged += ( _, _ )=>changed( );
        foreach ( var option in _options )
        {
            option.PropertyChanged += ( _, e )=>
            {
                if ( e.Property == MenuItem.IsCheckedProperty )
                {
                    changed( );
                }
            };
        }

        Results.SelectionChanged += async ( _, _ )=>
        {
            if ( ! _settingResults )
            {
                await execute( "find-selected" );
            }
        };
        _query.KeyDown += async ( _, e )=>
        {
            if ( e.Key == Key.Enter )
            {
                e.Handled = true;
                await execute( "find-next" );
            }
        };
    }
    internal void UpdateOptions( )=>_representation.IsEnabled = _optionsButton.IsEnabled = Scope != 2;
    internal void FocusQuery( )=>_query.Focus( );
    internal void FocusSource( bool replace )
    {
        _scope.SelectedIndex = 0;
        _representation.SelectedIndex = 0;
        if ( replace )
        {
            _replacementTools.IsExpanded = true;
        }

        UpdateLayout( );
        ( replace ? _replacement:_query ).Focus( );
    }
    internal void ShowResults( FindPanelResult[ ] results, string status, string? detail = null )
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
            Results.SelectedIndex = Results.SelectedIndex < 0 ? ( direction < 0 ? Results.ItemCount - 1:0 ):( Results.SelectedIndex + direction + Results.ItemCount ) % Results.ItemCount;
        }
        finally
        {
            _settingResults = false;
        }
        return true;
    }
    private static Control ResultRow( FindPanelResult? hit )
    {
        if ( hit == null )
            return new TextBlock( );
        var location = Text( hit.Location, "muted" );
        location.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip( location, hit.Location );
        var row = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness( 6, 3 ),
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
        AutomationProperties.SetName( row, hit.ToString( ) );
        ToolTip.SetTip( row, hit.ToString( ) );
        return row;
    }
}
