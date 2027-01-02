using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Finds the places of one Search Everywhere category, or of all of them, for a query; it owns its own debounce.</summary>
public delegate Task<IReadOnlyList<PlaceMatch>> PlaceSearch( string query, SearchCategory category, CancellationToken ct );

/// <summary>
/// Command search, and with a place search Search Everywhere: one query lists commands first and then text, structure, file and
/// change matches, filtered by a category strip that keeps the query. Enter runs a command or returns the chosen place.
/// </summary>
public sealed class SearchPalette : DialogView
{
    public TextBox Query { get; }
    public ListBox Results { get; }
    public TabStrip? Categories { get; }

    /// <summary>The place search started by the latest query or category change.</summary>
    public Task SearchTask { get; private set; } = Task.CompletedTask;

    private readonly AvaloniaList<object> _matches = [];
    private readonly TextBlock _hint;
    private readonly Func<string, IReadOnlyList<CommandMatch>> _commands;
    private readonly PlaceSearch? _places;
    // Session: kept, the palette is modal and cancels it when it closes.
    private readonly LatestOperation _placeWork = new();

    public SearchPalette( Func<string, IReadOnlyList<CommandMatch>> commands, PlaceSearch? places = null, SearchCategory category = SearchCategory.Actions, ImmutableArray<SearchCategory> categories = default )
    {
        _commands = commands;
        _places = places;
        CanResize = true;
        Classes.Add( StudioClasses.CommandPaletteWindow );
        Title = places is null ? NavigationText.SearchCommands2 : NavigationText.SearchEverywhere;

        Query = Forms.Register( "CommandQuery", new TextBox
        {
            PlaceholderText = places is null ? NavigationText.SearchByCommandPanelOrStyle : NavigationText.SearchEverywherePrompt,
            Classes = { StudioClasses.CommandPaletteQuery }
        } );
        AutomationProperties.SetName( Query, Title );
        Results = Forms.Register( "CommandResults", new ListBox
        {
            ItemsSource = _matches,
            ItemTemplate = new FuncDataTemplate<object>( BuildRow )
        } );
        AutomationProperties.SetName( Results, places is null ? NavigationText.MatchingCommands : NavigationText.SearchEverywhereResults );
        _hint = Forms.Register( "CommandHint", new TextBlock
        {
            Classes = { StudioClasses.Muted },
            TextWrapping = TextWrapping.Wrap
        } );
        var root = new Grid
        {
            RowDefinitions = new( "Auto,Auto,*,Auto" ),
            Classes = { StudioClasses.CommandPaletteLayout }
        };
        root.Children.Add( Query );
        if ( places is not null )
        {
            Categories = Forms.Register( "SearchCategories", CategoryStrip( category, categories.IsDefault ? [ .. Enum.GetValues<SearchCategory>() ] : categories ) );
            Categories.SelectionChanged += ( _, _ ) => Refresh();
            Place( root, Categories, 1 );
        }

        Place( root, Results, 2 );
        Place( root, _hint, 3 );
        Content = root;
        Query.TextChanged += ( _, _ ) => Refresh();
        // The list item takes keyboard focus, not its disabled visual. Replace both properties when a container is recycled.
        Results.ContainerPrepared += ( _, prepared ) =>
        {
            switch ( _matches[ prepared.Index ] )
            {
                case CommandMatch command:
                    Describe( prepared.Container, command.Title, command.DisabledReason ?? command.Category );
                    break;
                case PlaceMatch place:
                    Describe( prepared.Container, place.Title, place.Detail );
                    break;
            }
        };
        Results.SelectionChanged += ( _, _ ) => ShowHint();
        Results.DoubleTapped += ( _, _ ) => Choose();
        WindowKeyDown += HandlePaletteKey;
        Opened += ( _, _ ) =>
        {
            Query.Focus();
            Query.SelectAll();
        };
        Refresh();
    }

    public SearchCategory Category => ( Categories?.SelectedItem as TabStripItem )?.Tag is SearchCategory category ? category : SearchCategory.Actions;

    private static TabStrip CategoryStrip( SearchCategory selected, ImmutableArray<SearchCategory> categories )
    {
        var strip = new TabStrip();
        AutomationProperties.SetName( strip, NavigationText.SearchCategories );
        foreach ( var category in categories )
        {
            strip.Items.Add( new TabStripItem
            {
                Content = SearchEverywhere.CategoryName( category ),
                Tag = category
            } );
        }

        strip.SelectedIndex = Math.Max( 0, categories.IndexOf( selected ) );
        return strip;
    }

    internal void DescribeCategoryKeys( string prefix )
    {
        if ( Categories is null )
            return;

        for ( var index = 0; index < Math.Min( 9, Categories.ItemCount ); index ++ )
        {
            if ( Categories.Items[ index ] is TabStripItem { Content: string label } tab )
            {
                Describe( tab, label, ControlsText.Format( ControlsText.TwoPartDetail, label, prefix + ( index + 1 ) ) );
            }
        }
    }

    private void HandlePaletteKey( KeyEventArgs e )
    {
        switch ( e )
        {
            case { Key: Key.Escape }:
                e.Handled = true;
                Close();
                break;
            case { Key: Key.Enter }:
                e.Handled = true;
                Choose();
                break;
            // #709. Number the visible tabs, since an edition can omit individual search providers.
            case { KeyModifiers: KeyModifiers.Alt } when Categories is not null && e.Key - Key.D1 is var index and >= 0 and < 9 && index < Categories.ItemCount:
                e.Handled = true;
                Categories.SelectedIndex = index;
                Query.Focus();
                break;
            case { Key: Key.Tab } when Categories is { ItemCount: > 0 } && e.KeyModifiers.HasFlag( KeyModifiers.Control ):
                // Ctrl+Tab moves between categories without leaving the query, as the category strip's arrows do.
                e.Handled = true;
                var count = Categories.ItemCount;
                Categories.SelectedIndex = ( Categories.SelectedIndex + ( e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? count - 1 : 1 ) ) % count;
                break;
            case { Key: Key.Down or Key.Up } when Query.IsKeyboardFocusWithin:
                e.Handled = true;
                if ( Results.SelectedIndex is >= 0 and var selected )
                {
                    Results.ScrollIntoView( selected );
                    Results.UpdateLayout();
                    Results.ContainerFromIndex( selected )?.Focus( NavigationMethod.Directional );
                }
                break;
        }
    }

    /// <summary>Lists matching commands at once and starts the place search of the query; a later query cancels it.</summary>
    private void Refresh()
    {
        if ( IsClosed )
            return;
        var query = Query.Text ?? "";
        var category = Category;
        var commands = category switch
        {
            SearchCategory.Actions => _commands( query ),
            SearchCategory.All when query.Length == 0 => _commands( query ),
            SearchCategory.All => [ .. _commands( query ).Take( SearchEverywhere.GroupPreviewLimit ) ],
            _ => []
        };
        _placeWork.Cancel();
        _matches.Clear();
        AppendMatches( commands );
        if ( _places is null || category == SearchCategory.Actions || string.IsNullOrWhiteSpace( query ) )
        {
            SearchTask = Task.CompletedTask;
            return;
        }

        if ( _matches.Count == 0 )
        {
            _hint.Text = NavigationText.SearchEverywhereSearching;
        }
        SearchTask = LoadPlacesAsync( query, category, _placeWork.Begin() );
    }

    private async Task LoadPlacesAsync( string query, SearchCategory category, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            var places = await _places!( query, category, operation.Token );
            if ( operation.IsCurrent )
            {
                AppendMatches( places );
            }
        }
        catch ( OperationCanceledException )
        {
        }
    }

    /// <summary>Late book matches must not replace the command the reader is about to run.</summary>
    private void AppendMatches( IEnumerable<object> matches )
    {
        _matches.AddRange( matches );
        if ( Results.SelectedIndex < 0 && _matches.Count > 0 )
        {
            Results.SelectedIndex = 0;
        }
        ShowHint();
    }

    private void ShowHint()
    {
        var reason = ( Results.SelectedItem as CommandMatch )?.DisabledReason;
        AutomationProperties.SetHelpText( Results, reason );
        AutomationProperties.SetHelpText( Query, reason );
        _hint.Text = reason ?? ( Results.ItemCount, _places ) switch
        {
            ( 0, null ) => NavigationText.NoMatchingCommands,
            ( 0, _ ) => NavigationText.SearchEverywhereNoResults,
            ( _, null ) => NavigationText.EnterRunsTheSelectedCommandEscCloses,
            _ => NavigationText.SearchEverywhereHint
        };
    }

    private void Choose()
    {
        switch ( Results.SelectedItem )
        {
            case CommandMatch { DisabledReason: { } reason }:
                _hint.Text = reason;
                break;
            case CommandMatch command:
                Close( command.Id );
                break;
            case PlaceMatch place:
                Close( place );
                break;
        }
    }

    private static Control BuildRow( object? item, INameScope _ ) => item switch
    {
        CommandMatch command => ResultRow( command.Icon,
            command.Title,
            command.DisabledReason ?? command.Category,
            ShortcutLabel( command ),
            command.DisabledReason is not null ),
        PlaceMatch place => ResultRow( PlaceIcon( place.Category ), place.Title, place.Detail, SearchEverywhere.CategoryName( place.Category ), false ),
        _ => new TextBlock()
    };

    private static string? ShortcutLabel( CommandMatch command )
    {
        if ( command.Checked is not { } enabled )
            return command.Shortcut;
        var state = enabled ? ControlsText.On : ControlsText.Off;
        return string.IsNullOrEmpty( command.Shortcut ) ? state : state + Environment.NewLine + command.Shortcut;
    }

    private static string PlaceIcon( SearchCategory category ) => category switch
    {
        SearchCategory.Structure => "outline",
        SearchCategory.Files => "folder",
        SearchCategory.Changes => "compare",
        _ => "document"
    };

    private static Grid ResultRow( string? icon, string title, string detail, string? trailing, bool unavailable )
    {
        var row = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" ),
            Classes = { StudioClasses.CommandPaletteRow }
        };
        var glyph = icon is not null ? Glyph( icon ) : new Viewbox();
        glyph.Classes.Add( StudioClasses.CommandPaletteIcon );
        row.Children.Add( glyph );
        row.Classes.Set( StudioClasses.CommandUnavailable, unavailable );

        // An unavailable command stays listed with its reason but is disabled, so it reads and is announced as such.
        row.IsEnabled = !unavailable;
        Place( row,
            new StackPanel
            {
                Classes = { StudioClasses.CommandPaletteText },
                Children =
                {
                    new TextBlock
                {
                    Text = title,
                    FontWeight = FontWeight.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                    new TextBlock
                {
                    Text = detail,
                    Classes = { StudioClasses.Muted },
                    TextWrapping = TextWrapping.Wrap
                }
                }
            },
            0,
            1 );
        Place( row, new TextBlock
        {
            Text = trailing ?? "",
            Classes = { StudioClasses.Muted, StudioClasses.CommandPaletteShortcut },
            VerticalAlignment = VerticalAlignment.Center
        }, 0, 2 );
        return row;
    }

    protected override void Dispose( bool disposing )
    {
        if ( disposing && !IsClosed )
        {
            _placeWork.Dispose();
        }

        base.Dispose( disposing );
    }
}
