using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// The contents as a list with a filter (#414). Beside the text, choosing a row goes there at once. In front of the text, the arrow keys only look for a place, and
/// Enter or a tap closes the list and goes there. The branches fold when the contents have levels.
/// </summary>
public sealed class ContentsList
{
    private readonly IBookNavigationHost _host;
    private readonly ReadingContents _contents;
    private readonly Action? _close;
    private readonly StackPanel _tools;
    private readonly TextBlock _nothing = WrappedText( NavigationText.NoMatchingContents );
    private readonly SuppressionScope _filling = new();
    private ImmutableArray<ContentsRow> _rows = [];
    private object? _marked;
    private ContentsTarget? _asked;
    private bool _byKey;

    /// <param name="host">The window that owns the list.</param>
    /// <param name="contents">The contents that every list of the window shows.</param>
    /// <param name="close">Closes a list in front of the text.</param>
    public ContentsList( IBookNavigationHost host, ReadingContents contents, Action? close = null )
    {
        ( _host, _contents, _close ) = ( host, contents, close );
        _tools = Row( Tool( Glyph( "chevron-down" ), NavigationText.ExpandAllContents, () => contents.FoldAll( false ) ),
            Tool( Glyph( "chevron-right" ), NavigationText.CollapseAllContents, () => contents.FoldAll( true ) ),
            Tool( Glyph( "target" ), NavigationText.RevealCurrentContents, RevealCurrent ) );
        Heading = new()
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children = { Filter, At( _tools, 0, 1 ) }
        };
        Body = new()
        {
            Children = { List, _nothing }
        };
        Describe( Filter, NavigationText.FilterContents );
        AutomationProperties.SetName( List, ControlsText.Contents );
        // The text property changes at once; the list follows without waiting for a layout pass and without navigating.
        Filter.WhenTextChanges( () =>
        {
            if ( !host.Closed )
            {
                Show();
            }
        } );
        Filter.AddHandler( InputElement.KeyDownEvent, OnFilterKey, RoutingStrategies.Tunnel );
        List.AddHandler( InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel );
        List.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => ( _byKey, _marked ) = ( false, List.SelectedItem ), RoutingStrategies.Tunnel, true );
        List.AddHandler( InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, true );
        List.SelectionChanged += ( _, _ ) =>
        {
            if ( close is null && !_filling.Suppressed && !host.Rendering && Selected is { } target )
            {
                Go( target );
            }
        };
    }

    public TextBox Filter { get; } = new()
    {
        PlaceholderText = NavigationText.FilterContents
    };

    public ListBox List { get; } = new()
    {
        Classes = { StudioClasses.ContentsList }
    };

    /// <summary>The filter, and beside it what folds the branches and finds the current entry.</summary>
    public Grid Heading { get; }

    /// <summary>The rows, or the note that the filter matches none.</summary>
    public Panel Body { get; }

    private ContentsTarget? Selected => ( List.SelectedItem as ListBoxItem )?.Tag as ContentsTarget;

    private bool Filtered => !string.IsNullOrWhiteSpace( Filter.Text );

    /// <summary>
    /// Shows the entries as they are now. Rows that stay keep their controls, and with them the scroll position, the selection and the focus. Showing never navigates.
    /// </summary>
    public void Show()
    {
        using ( _filling.Enter() )
        {
            NavigationMethod? focused = List.IsKeyboardFocusWithin ? FocusMethodIn( List ) : null;
            // In front of the text the reader looks for a place, so the selection stays with the row that was reached.
            var entry = _close is not null && Selected is { } reached ? reached.Index : _contents.Current;
            var shown = _contents.Shown( Filter.Text );
            _tools.IsVisible = _contents.HasLevels;
            _nothing.IsVisible = Filtered && shown.IsEmpty;
            Replace( [ .. shown.Select( index => _contents.Row( index, !Filtered ) ) ] );
            for ( var row = 0; row < shown.Length; row ++ )
            {
                ( ( ListBoxItem ) List.Items[ row ]! ).Tag = _contents.Targets[ shown[ row ] ];
            }

            List.SelectedIndex = shown.IndexOf( _contents.Visible( entry, shown ) );
            if ( focused is { } method && !List.IsKeyboardFocusWithin )
            {
                FocusEntry( method );
            }
        }
    }

    /// <summary>The marked entry takes the focus, so that the arrow keys go on from the place that is being read. Like the platform's, they move the selection without a ring.</summary>
    public void FocusEntry( NavigationMethod method = NavigationMethod.Unspecified )
    {
        List.UpdateLayout();
        var row = List.SelectedItem as ListBoxItem ?? List.Items.OfType<ListBoxItem>().FirstOrDefault();
        if ( row?.Focus( method ) != true )
        {
            List.Focus();
        }
    }

    private static Button Tool( Control icon, string title, Action action )
    {
        Button tool = new()
        {
            Content = icon,
            Classes = { StudioClasses.Command, StudioClasses.IconCommand }
        };
        Describe( tool, title );
        tool.Click += ( _, _ ) => action();
        return tool;
    }

    /// <summary>Puts new rows in the place of those that differ, which stand between the first and the last rows that both have in common.</summary>
    private void Replace( ImmutableArray<ContentsRow> rows )
    {
        if ( List.Classes.Contains( StudioClasses.ContentsTree ) != _contents.HasLevels )
        {
            List.Classes.Set( StudioClasses.ContentsTree, _contents.HasLevels );
            List.Items.Clear();
            _rows = [];
        }

        var common = Math.Min( rows.Length, _rows.Length );
        var above = Enumerable.Range( 0, common ).TakeWhile( row => rows[ row ] == _rows[ row ] ).Count();
        var below = Enumerable.Range( 1, common - above ).TakeWhile( row => rows[ ^ row ] == _rows[ ^ row ] ).Count();
        for ( var row = _rows.Length - below - 1; row >= above; row -- )
        {
            List.Items.RemoveAt( row );
        }

        for ( var row = above; row < rows.Length - below; row ++ )
        {
            List.Items.Insert( row, CreateRow( rows[ row ] ) );
        }

        _rows = rows;
    }

    private ListBoxItem CreateRow( ContentsRow row )
    {
        var label = row.Missing ? ControlsText.Format( NavigationText.ContentsMissingAnchor, row.Label ) : row.Label;
        ListBoxItem item = new();
        Control content = ChromeText( label );
        if ( _contents.HasLevels )
        {
            content = new Grid
            {
                ColumnDefinitions = new( "Auto,*" ),
                Children =
                {
                    Branch( item, row ), At( content, 0, 1 )
                }
            };
        }

        content.Margin = new( row.Depth * StudioLayout.Number( "Contents.Indent", List ), 0, 0, 0 );
        item.Content = content;
        Describe( item, ControlsText.Format( ControlsText.TwoPartDetail, label, row.Path ) );
        return item;
    }

    /// <summary>What folds or opens the entries below a row; its place stays empty before an entry without any. The keyboard folds with the arrow keys instead.</summary>
    private Panel Branch( ListBoxItem item, ContentsRow row )
    {
        Panel branch = new()
        {
            Classes = { StudioClasses.ContentsBranch }
        };
        if ( row.Folded is not { } folded )
            return branch;
        var mark = Tool( Glyph( folded ? "chevron-right" : "chevron-down" ),
            ControlsText.Format( folded ? NavigationText.ExpandContentsEntry : NavigationText.CollapseContentsEntry, row.Label ),
            () => _contents.Fold( ( ( ContentsTarget ) item.Tag! ).Index, !folded ) );
        mark.Focusable = false;
        branch.Children.Add( mark );
        return branch;
    }

    private void Go( ContentsTarget target ) => _host.Events.Start( async () =>
    {
        var byKey = _byKey;
        _asked = target;
        _close?.Invoke();
        await _contents.GoAsync( target );
        // Code takes the focus to its caret, and the next arrow key still belongs to the contents.
        if ( !byKey || _close is not null || _host.Closed )
            return;
        // An entry that leads nowhere gives the mark back. The keys stay on it, otherwise they would never come past it.
        var row = _contents.Shown( Filter.Text ).IndexOf( target.Index );
        if ( row >= 0 && ReferenceEquals( _asked, target ) )
        {
            using ( _filling.Enter() )
            {
                List.SelectedIndex = row;
            }
        }

        FocusEntry();
    } );

    private void RevealCurrent()
    {
        if ( _contents.Current < 0 )
            return;
        _contents.RevealCurrent();
        if ( !_contents.Shown( Filter.Text ).Contains( _contents.Current ) )
        {
            Filter.Text = "";
        }

        using ( _filling.Enter() )
        {
            List.SelectedIndex = _contents.Shown( Filter.Text ).IndexOf( _contents.Current );
        }

        List.ScrollIntoView( List.SelectedIndex );
    }

    /// <summary>
    /// Beside the text a press has already gone to another row, and one on the marked row goes back to the beginning of its entry. In front of the text every press waits for its
    /// release. A tap does not serve here: the platform reports none for a press that soon follows a swipe from the same place.
    /// </summary>
    private void OnReleased( object? sender, PointerReleasedEventArgs e )
    {
        if ( e is { InitialPressMouseButton: MouseButton.Left, Source: Visual hit } && hit.FindAncestorOfType<Button>( true ) is null &&
            hit.FindAncestorOfType<ListBoxItem>( true ) is { IsSelected: true, Tag: ContentsTarget target } row && ( _close is not null || ReferenceEquals( row, _marked ) ) &&
            new Rect( row.Bounds.Size ).Contains( e.GetPosition( row ) ) )
        {
            Go( target );
        }
    }

    private void OnFilterKey( object? sender, KeyEventArgs e )
    {
        if ( e is not { Key: Key.Down, KeyModifiers: KeyModifiers.None } )
            return;
        e.Handled = true;
        FocusEntry( NavigationMethod.Directional );
    }

    private void OnKey( object? sender, KeyEventArgs e )
    {
        _byKey = true;
        if ( e.KeyModifiers != KeyModifiers.None || Selected is not { } target )
            return;
        var row = List.SelectedIndex;
        switch ( e.Key, _rows[ row ].Folded )
        {
            case ( Key.Enter, _ ):
                Go( target );
                break;
            case ( Key.Left, false ):
                _contents.Fold( target.Index, true );
                break;
            case ( Key.Right, true ):
                _contents.Fold( target.Index, false );
                break;
            case ( Key.Left, _ ) when Above( row ) is >= 0 and var above:
                Select( above );
                break;
            case ( Key.Right, false ):
                Select( row + 1 );
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>The row of the entry that a row stands under.</summary>
    private int Above( int row )
    {
        var depth = _rows[ row ].Depth;
        while ( row >= 0 && _rows[ row ].Depth >= depth )
        {
            row --;
        }

        return row;
    }

    private void Select( int row )
    {
        List.SelectedIndex = row;
        FocusEntry();
    }
}
