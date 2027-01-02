using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Threading;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.UI.Controls;

public sealed record ViewChoice<T>( T Value, string Caption )
{
    public override string ToString() => Caption;
}

public static class StudioControls
{
    /// <summary>
    /// Makes a choice field as wide as its longest choice in its current font, in the interface language, so
    /// that no choice is cut off and choosing another one does not move nearby controls.
    /// </summary>
    public static void FitChoice( ComboBox choice ) => choice.MinWidth = ChoiceWidth( choice, option => option?.ToString() ?? "" );

    /// <summary>The width that shows every choice of a field whole, in its current font and with its button.</summary>
    /// <param name="choice">The field, which has its styles.</param>
    /// <param name="caption">What the field shows for one of its items.</param>
    public static double ChoiceWidth( ComboBox choice, Func<object?, string> caption )
    {
        const double choiceButtonWidth = 32;
        var probe = new TextBlock
        {
            FontSize = choice.FontSize,
            FontFamily = choice.FontFamily,
            FontWeight = choice.FontWeight
        };
        var widest = choice.Items.Max( option =>
        {
            probe.Text = caption( option );
            probe.Measure( Size.Infinity );
            return probe.DesiredSize.Width;
        } );
        return Math.Ceiling( widest + choice.Padding.Left + choice.Padding.Right + choice.BorderThickness.Left + choice.BorderThickness.Right + choiceButtonWidth );
    }

    /// <summary>The theme's resource for the font of the interface, which depends on the script of its language.</summary>
    public const string InterfaceFontResource = "ContentControlThemeFontFamily";

    /// <summary>The width of a line of text in the font of the interface, for a control that needs it before it stands in the window.</summary>
    /// <param name="text">The line.</param>
    /// <param name="fontSize">Its size, when it is not the size of ordinary text.</param>
    public static double TextWidth( string text, double? fontSize = null )
    {
        var probe = new TextBlock
        {
            Text = text
        };
        // A text outside the window has the font of the platform, whose substitutes for other scripts have other widths.
        if ( Application.Current?.FindResource( InterfaceFontResource ) is FontFamily family )
        {
            probe.FontFamily = family;
        }
        if ( fontSize is { } size )
        {
            probe.FontSize = size;
        }

        probe.Measure( Size.Infinity );
        return probe.DesiredSize.Width;
    }

    public static T RegisterControl<T>( INameScope names, string name, T control ) where T : Control
    {
        control.Name = name;
        names.Register( name, control );
        return control;
    }

    /// <summary>
    /// Runs <paramref name="changed"/> as soon as the field's text changes, also when code sets it. The field's own
    /// text-changed event is raised later, after the caller has gone on, so a dialog that must be consistent at once
    /// follows the text property through this one owner.
    /// </summary>
    public static void WhenTextChanges( this TextBox field, Action changed ) => field.PropertyChanged += ( _, change ) =>
    {
        if ( change.Property == TextBox.TextProperty )
        {
            changed();
        }
    };

    private sealed record IconSet( IReadOnlyDictionary<string, StreamGeometry> Geometries, double Grid, double StrokeWidth );

    private static readonly Lazy<IconSet> Icons = new( ReadIcons );

    /// <summary>Selects the tab whose tag identifies it, so selection never depends on insertion order.</summary>
    public static void SelectTab( TabControl tabs, object identity )
    {
        if ( tabs.Items.OfType<TabItem>().FirstOrDefault( item => Equals( item.Tag, identity ) ) is { } tab )
        {
            tabs.SelectedItem = tab;
        }
    }

    public static T SelectedTab<T>( TabControl tabs, T fallback ) where T : struct, Enum => tabs.SelectedItem is TabItem { Tag: T tag } ? tag : fallback;

    /// <summary>Reads the dock pane identity of the selected tool tab; the dock workspace owns these tags.</summary>
    public static string? SelectedPane( TabControl tabs ) => ( tabs.SelectedItem as TabItem )?.Tag as string;

    public static void Describe( Control control, string? name )
    {
        AutomationProperties.SetName( control, name );
        ToolTip.SetTip( control, name );
    }

    public static void Describe( Control control, string? name, string? help )
    {
        AutomationProperties.SetName( control, name );
        Explain( control, help );
    }

    public static void Explain( Control control, string? help )
    {
        AutomationProperties.SetHelpText( control, help );
        ToolTip.SetTip( control, help );
    }

    /// <summary>How the focus goes on from a control: with a ring when the keyboard had brought it there, and without one after the mouse or a finger.</summary>
    public static NavigationMethod FocusMethod( object? from ) =>
        from is StyledElement { Classes: var classes } && classes.Contains( ":focus-visible" ) ? NavigationMethod.Directional : NavigationMethod.Unspecified;

    /// <summary>How the focus goes on from the control of the same window that has it now.</summary>
    public static NavigationMethod FocusMethodIn( Visual view ) => FocusMethod( FocusedIn( view ) );

    /// <summary>How the focus goes on from a control inside the given one, or null while the focus is somewhere else.</summary>
    public static NavigationMethod? FocusInside( Visual? view ) => view is InputElement { IsKeyboardFocusWithin: true } ? FocusMethodIn( view ) : null;

    /// <summary>The control that has the focus in the window of a view.</summary>
    public static IInputElement? FocusedIn( Visual view ) => TopLevel.GetTopLevel( view )?.FocusManager.GetFocusedElement();

    /// <summary>The caption of a field that has no value to show.</summary>
    public const string NoValue = "—";

    public static FontFamily Serif => new( "avares://BookProof.UI/Assets/Fonts#DejaVu Serif" );

    public static FontFamily Mono => new( "avares://BookProof.UI/Assets/Fonts#DejaVu Sans Mono" );

    public static TextBlock Text( string text, string? styleClass = null )
    {
        var c = new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center
        };
        if ( styleClass is not null )
        {
            c.Classes.Add( styleClass );
        }

        return c;
    }

    public static TextBlock ChromeText( string value, string? styleClass = null )
    {
        var text = Text( value, styleClass );
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextWrapping = TextWrapping.NoWrap;
        text.MaxLines = 1;
        text.MinWidth = 0;
        text.ClipToBounds = true;
        text.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == TextBlock.TextProperty )
            {
                Describe( text, text.Text ?? "" );
            }
        };
        Describe( text, value );
        return text;
    }

    /// <summary>Explanatory text that wraps to the width of its container.</summary>
    public static TextBlock WrappedText( string text ) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap
    };

    /// <summary>The heading of a panel's group, which wraps in a narrow panel rather than being cut at its edge.</summary>
    public static TextBlock Heading( string text ) => AsHeading( new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = FontWeight.SemiBold,
        Classes = { StudioClasses.PanelHeading }
    }, 2 );

    /// <summary>A text that introduces what follows it. A screen reader says so and moves from one heading to the next (WCAG 2.2, 1.3.1).</summary>
    public static TextBlock AsHeading( TextBlock text, int level )
    {
        AutomationProperties.SetHeadingLevel( text, level );
        return text;
    }

    /// <summary>A message that changes while its dialog or panel is open. A screen reader speaks the new text although the focus stays elsewhere (WCAG 2.2, 4.1.3).</summary>
    public static TextBlock Announced( TextBlock message )
    {
        AutomationProperties.SetLiveSetting( message, AutomationLiveSetting.Polite );
        return message;
    }

    public static TextBox Field( string placeholder )
    {
        var t = new TextBox
        {
            PlaceholderText = placeholder,
            Classes = { StudioClasses.Field }
        };
        AutomationProperties.SetName( t, placeholder );
        return t;
    }

    public static ComboBox Choice( string label, params string[] values ) => ChoiceItems( label, values );

    /// <summary>
    /// Runs a choice's consequences once its drop-down has closed. Avalonia raises SelectionChanged for an item picked in
    /// the open drop-down before it closes the popup; replacing the box's items, its panel or the box itself at that point
    /// changes visuals the closing popup is still detaching. Changes to a closed box, by code or keys, run at once.
    /// </summary>
    public static void AfterDropDownCloses( this ComboBox box, Action consequence )
    {
        if ( !box.IsDropDownOpen )
        {
            consequence();
            return;
        }
        Dispatcher.UIThread.Post( consequence );
    }

    public static ComboBox Choice<T>( string label, params ViewChoice<T>[] values ) => ChoiceItems( label, values );

    private static ComboBox ChoiceItems( string label, IEnumerable values )
    {
        var box = new ComboBox
        {
            ItemsSource = values,
            SelectedIndex = 0,
            Classes = { StudioClasses.Choice }
        };
        AutomationProperties.SetName( box, label );
        return box;
    }

    /// <summary>One row of a property grid: the whole label on the left, its value or editor at the right edge, a rule below.</summary>
    public static Control InspectorField( string label, Control control )
    {
        NameField( control, label );
        control.HorizontalAlignment = HorizontalAlignment.Right;
        return new Border
        {
            Child = new InspectorRow( Text( label ), control )
            {
                Classes = { StudioClasses.InspectorField }
            },
            Classes = { StudioClasses.PropertyRow }
        };
    }

    /// <summary>A caption in the capitals of the interface language, as section and source headings show it.</summary>
    public static string Capitals( string caption ) => caption.ToUpper( CultureInfo.CurrentUICulture );

    /// <summary>The caption of a group of property rows.</summary>
    public static TextBlock PropertySection( string caption ) => Text( Capitals( caption ), StudioClasses.PropertySection );

    public static Control Labeled( string label, Control control )
    {
        NameField( control, label );
        return new StackPanel
        {
            Classes = { StudioClasses.FieldLabel },
            Children = { Text( label, StudioClasses.Muted ), control }
        };
    }

    /// <summary>Gives a field the accessible name of its visible label unless it already has a more specific one.</summary>
    public static void NameField( Control field, string label )
    {
        if ( string.IsNullOrEmpty( AutomationProperties.GetName( field ) ) )
        {
            AutomationProperties.SetName( field, label );
        }
    }

    public static WrapPanel Wrap( params Control[] controls )
    {
        var panel = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        panel.Classes.Add( StudioClasses.WrapRow );
        foreach ( var control in controls )
        {
            panel.Children.Add( control );
        }
        return panel;
    }

    /// <summary>
    /// A menu that lists its items anew each time it opens. Avalonia ties a menu to the list that it has when it opens for the first time, and a menu
    /// that never had an item has none. Such a menu stays empty for good, so this one gets its list here (#709).
    /// </summary>
    public static MenuFlyout ListedMenu( Func<IEnumerable<MenuItem>> list )
    {
        var menu = new MenuFlyout();
        menu.Items.Clear();
        menu.Opening += ( _, _ ) =>
        {
            menu.Items.Clear();
            foreach ( var item in list() )
            {
                menu.Items.Add( item );
            }
        };
        return menu;
    }

    /// <summary>
    /// Opens a menu below a control that stands for it, such as the button of a command. Avalonia opens a context menu only at a control it
    /// belongs to, so the menu of another control belongs to <paramref name="anchor"/> until it closes (#63).
    /// </summary>
    public static void OpenMenu( ContextMenu menu, Control anchor )
    {
        if ( menu.IsOpen )
            return;
        // Another menu still open here gives its place back first, or it would take the place of this one as it closes.
        anchor.ContextMenu?.Close();
        var own = anchor.ContextMenu;
        anchor.ContextMenu = menu;
        menu.Closed += GiveBack;
        // The request of the menu key, which lets the menu read its state first and which has no place of a pointer.
        anchor.RaiseEvent( new ContextRequestedEventArgs() );
        return;

        void GiveBack( object? sender, RoutedEventArgs e )
        {
            menu.Closed -= GiveBack;
            anchor.ContextMenu = own;
        }
    }

    /// <summary>
    /// A horizontal row of the controls in order. The row only reads them, so an array of buttons or another derived control
    /// type is passed as the sequence it is, without a covariant conversion to an array of controls.
    /// </summary>
    public static StackPanel Row( params IEnumerable<Control> controls )
    {
        var s = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.InlineRow },
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach ( var c in controls )
        {
            s.Children.Add( c );
        }

        return s;
    }

    /// <summary>An icon and its caption, which takes more lines where the row has too little width for it (#521).</summary>
    public static StackPanel IconLabel( Control icon, TextBlock caption ) => new IconLabelRow
    {
        Orientation = Orientation.Horizontal,
        Classes = { StudioClasses.InlineRow },
        VerticalAlignment = VerticalAlignment.Center,
        Children = { icon, caption }
    };

    /// <summary>A row with the spacing of <see cref="Row"/> that goes on below where the controls do not fit beside each other (#471).</summary>
    public static WrapPanel WrappingRow( params IEnumerable<Control> controls )
    {
        var row = new WrapPanel
        {
            Classes = { StudioClasses.WrappingRow },
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.AddRange( controls );
        return row;
    }

    /// <summary>
    /// The controls in order, one in each column that the layout metric <paramref name="columns"/> states, so a long value is cut in its
    /// own column and moves no control after it out of the window. <paramref name="style"/> gives the space between the columns.
    /// </summary>
    public static Grid InColumns( string columns, string style, params Control[] controls )
    {
        Grid row = new()
        {
            ColumnDefinitions = StudioLayout.Columns( columns ),
            Classes = { style }
        };
        for ( var column = 0; column < controls.Length; column ++ )
        {
            Place( row, controls[ column ], 0, column );
        }

        return row;
    }

    /// <summary>Stack ribbon controls vertically using the same spacing in the renderer and feature fields.</summary>
    public static StackPanel Column( params Control[] controls )
    {
        var panel = new StackPanel
        {
            Classes = { StudioClasses.RibbonStack }
        };
        panel.Children.AddRange( controls );
        return panel;
    }

    public static Border Surface( Control control ) => new()
    {
        Classes = { StudioClasses.Surface },
        Child = control
    };

    public static Control Columns( params Control[] panes )
    {
        var grid = new Grid
        {
            ColumnDefinitions = new( string.Join( ",5,", panes.Select( _ => "*" ) ) )
        };
        for ( var i = 0; i < panes.Length; i ++ )
        {
            Place( grid, panes[ i ], 0, i * 2 );
            if ( i > 0 )
            {
                Place( grid, Splitter(), 0, i * 2 - 1 );
            }
        }
        return grid;
    }

    public static GridSplitter Splitter( bool horizontal = false )
    {
        var divider = new GridSplitter
        {
            Background = Brushes.Transparent,
            ResizeDirection = horizontal ? GridResizeDirection.Rows : GridResizeDirection.Columns
        };
        AutomationProperties.SetName( divider, ControlsText.ResizePanels );
        return divider;
    }

    public static T At<T>( T c, int row, int column = 0 ) where T : Control
    {
        Grid.SetRow( c, row );
        Grid.SetColumn( c, column );
        return c;
    }

    public static void Place( Grid grid, Control control, int row, int col = 0 ) => grid.Children.Add( At( control, row, col ) );

    /// <summary>
    /// The icons that point along the reading direction and so turn round with a right-to-left interface (#521). Every other
    /// icon shows a letter, an object or a property of the book, such as its alignment, and looks alike in both directions.
    /// </summary>
    private static readonly FrozenSet<string> ReadingDirectionIcons = FrozenSet.Create( "previous", "next", "undo", "redo", "chevron-left", "chevron-right", "apply-next" );

    /// <summary>Whether an icon only says where to go in the reading direction, and not what is there.</summary>
    public static bool PointsAlongReading( string id ) => ReadingDirectionIcons.Contains( id );

    public static Viewbox Glyph( string id, string? role = null )
    {
        if ( role is not null && role is not ( "muted" or "selected" or "success" or "danger" or "warning" or "disabled" ) )
        {
            throw new ArgumentOutOfRangeException( nameof( role ) );
        }

        var icons = Icons.Value;
        var path = new Path
        {
            Width = icons.Grid,
            Height = icons.Grid,
            Data = IconGeometry( id ),
            StrokeThickness = icons.StrokeWidth,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Classes = { StudioClasses.Icon }
        };
        if ( role is not null )
        {
            path.Classes.Add( StudioClasses.Prefixes.IconRole + role );
        }

        var glyph = new Viewbox
        {
            Classes = { StudioClasses.Glyph },
            Child = path
        };
        if ( !PointsAlongReading( id ) )
        {
            glyph.FlowDirection = FlowDirection.LeftToRight;
        }
        return glyph;
    }

    public static StreamGeometry IconGeometry( string id ) => Icons.Value.Geometries.GetValueOrDefault( id, Icons.Value.Geometries[ "document" ] );

    /// <summary>Reads the icon grid, stroke width and geometries from the shared icon manifest.</summary>
    private static IconSet ReadIcons()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof.UI/Assets/Icons/icons.json" ) );
        using var json = JsonDocument.Parse( stream );
        var root = json.RootElement;
        var geometries = root.GetProperty( "icons" ).EnumerateArray().ToDictionary( i => i.GetProperty( "id" ).GetString()!,
            i => StreamGeometry.Parse( string.Join( " ", i.GetProperty( "paths" ).EnumerateArray().Select( p => p.GetString() ) ) ) );
        return new( geometries, root.GetProperty( "grid" ).GetDouble(), root.GetProperty( "strokeWidth" ).GetDouble() );
    }

    /// <summary>
    /// A command with a menu of choices beside it. Avalonia runs the command of a split button when Enter or Space is released. The key that opened the
    /// folded group of the button, or closed a dialog above it, was pressed elsewhere, and its release must not run the command.
    /// </summary>
    public static SplitButton SplitCommand( string id, object face, FlyoutBase choices )
    {
        var pressed = false;
        var button = new SplitButton
        {
            Tag = id,
            Content = face,
            Flyout = choices,
            Classes = { StudioClasses.RibbonLarge }
        };
        button.AddHandler( InputElement.KeyDownEvent, ( _, e ) => pressed |= e.Key is Key.Enter or Key.Space, RoutingStrategies.Tunnel );
        button.AddHandler( InputElement.KeyUpEvent, Release, RoutingStrategies.Tunnel );
        button.LostFocus += ( _, _ ) => pressed = false;
        return button;

        void Release( object? sender, KeyEventArgs e )
        {
            if ( e.Key is not ( Key.Enter or Key.Space ) )
                return;
            e.Handled |= !pressed;
            pressed = false;
        }
    }

    /// <summary>A named, described command button of a docked panel that runs a panel action rather than a routed command.</summary>
    public static Button PanelAction( INameScope names, string name, string label, Action run )
    {
        var button = RegisterControl( names, name, new Button
        {
            Content = label,
            Classes = { StudioClasses.Command }
        } );
        Describe( button, label );
        button.Click += ( _, _ ) => run();
        return button;
    }
}
