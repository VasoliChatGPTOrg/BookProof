global using static Vipl.BookProof.App.Shell.StudioControls;
using System.Collections;
using System.Globalization;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Threading;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Shell;

internal sealed record ViewChoice<T>( T Value, string Caption )
{
    public override string ToString() => Caption;
}

internal static class StudioControls
{
    internal static T RegisterControl<T>( INameScope names, string name, T control ) where T : Control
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
    internal static void WhenTextChanges( this TextBox field, Action changed ) => field.PropertyChanged += ( _, change ) =>
    {
        if ( change.Property == TextBox.TextProperty )
        {
            changed();
        }
    };

    /// <summary>Pointer travel, in device-independent pixels, before a press becomes a drag.</summary>
    private const double DragThreshold = 8;

    private sealed record IconSet( IReadOnlyDictionary<string, StreamGeometry> Geometries, double Grid, double StrokeWidth );

    private static readonly Lazy<IconSet> Icons = new( ReadIcons );

    internal static bool ExceedsDragThreshold( Point origin, Point current ) => Math.Abs( current.X - origin.X ) + Math.Abs( current.Y - origin.Y ) > DragThreshold;

    internal static string SideCaption( BookSide side ) => UiText.Caption( side );

    /// <summary>Selects the tab whose tag identifies it, so selection never depends on insertion order.</summary>
    internal static void SelectTab( TabControl tabs, object identity )
    {
        if ( tabs.Items.OfType<TabItem>().FirstOrDefault( item => Equals( item.Tag, identity ) ) is { } tab )
        {
            tabs.SelectedItem = tab;
        }
    }

    internal static T SelectedTab<T>( TabControl tabs, T fallback ) where T : struct, Enum => tabs.SelectedItem is TabItem { Tag: T tag } ? tag : fallback;

    /// <summary>Reads the dock pane identity of the selected tool tab; the dock workspace owns these tags.</summary>
    internal static string? SelectedPane( TabControl tabs ) => ( tabs.SelectedItem as TabItem )?.Tag as string;

    internal static void Describe( Control control, string? name )
    {
        AutomationProperties.SetName( control, name );
        ToolTip.SetTip( control, name );
    }

    internal static void Describe( Control control, string? name, string? help )
    {
        AutomationProperties.SetName( control, name );
        Explain( control, help );
    }

    internal static void Explain( Control control, string? help )
    {
        AutomationProperties.SetHelpText( control, help );
        ToolTip.SetTip( control, help );
    }

    internal static FontFamily Serif => new( "avares://BookProof/Assets/Fonts#DejaVu Serif" );

    internal static FontFamily Mono => new( "avares://BookProof/Assets/Fonts#DejaVu Sans Mono" );

    internal static TextBlock Text( string text, string? styleClass = null )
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

    internal static TextBlock ChromeText( string value, string? styleClass = null )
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
    internal static TextBlock WrappedText( string text ) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap
    };

    internal static TextBlock Heading( string text ) => new()
    {
        Text = text,
        FontWeight = FontWeight.SemiBold,
        Classes = { StudioClasses.PanelHeading }
    };

    internal static TextBox Field( string placeholder )
    {
        var t = new TextBox
        {
            PlaceholderText = placeholder,
            Classes = { StudioClasses.Field }
        };
        AutomationProperties.SetName( t, placeholder );
        return t;
    }

    internal static ComboBox Choice( string label, params string[] values ) => ChoiceItems( label, values );

    /// <summary>
    /// Runs a choice's consequences once its drop-down has closed. Avalonia raises SelectionChanged for an item picked in
    /// the open drop-down before it closes the popup; replacing the box's items, its panel or the box itself at that point
    /// changes visuals the closing popup is still detaching. Changes to a closed box, by code or keys, run at once.
    /// </summary>
    internal static void AfterDropDownCloses( this ComboBox box, Action consequence )
    {
        if ( !box.IsDropDownOpen )
        {
            consequence();
            return;
        }
        Dispatcher.UIThread.Post( consequence );
    }

    internal static ComboBox Choice<T>( string label, params ViewChoice<T>[] values ) => ChoiceItems( label, values );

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
    internal static Control InspectorField( string label, Control control )
    {
        var row = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.InspectorField }
        };
        row.Children.Add( Text( label ) );
        NameField( control, label );
        control.HorizontalAlignment = HorizontalAlignment.Right;
        Place( row, control, 0, 1 );
        return new Border
        {
            Child = row,
            Classes = { StudioClasses.PropertyRow }
        };
    }

    /// <summary>The caption of a group of property rows.</summary>
    internal static TextBlock PropertySection( string caption ) => Text( caption.ToUpper( CultureInfo.CurrentUICulture ), StudioClasses.PropertySection );

    internal static Control Labeled( string label, Control control )
    {
        NameField( control, label );
        return new StackPanel
        {
            Classes = { StudioClasses.FieldLabel },
            Children = { Text( label, StudioClasses.Muted ), control }
        };
    }

    /// <summary>Gives a field the accessible name of its visible label unless it already has a more specific one.</summary>
    internal static void NameField( Control field, string label )
    {
        if ( string.IsNullOrEmpty( AutomationProperties.GetName( field ) ) )
        {
            AutomationProperties.SetName( field, label );
        }
    }

    internal static WrapPanel Wrap( params Control[] controls )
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
    /// A horizontal row of the controls in order. The row only reads them, so an array of buttons or another derived control
    /// type is passed as the sequence it is, without a covariant conversion to an array of controls.
    /// </summary>
    internal static StackPanel Row( params IEnumerable<Control> controls )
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

    internal static Border Surface( Control control ) => new()
    {
        Classes = { StudioClasses.Surface },
        Child = control
    };

    internal static Control Columns( params Control[] panes )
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

    internal static GridSplitter Splitter( bool horizontal = false ) => new()
    {
        Background = Brushes.Transparent,
        ResizeDirection = horizontal ? GridResizeDirection.Rows : GridResizeDirection.Columns
    };

    internal static T At<T>( T c, int row, int column = 0 ) where T : Control
    {
        Grid.SetRow( c, row );
        Grid.SetColumn( c, column );
        return c;
    }

    internal static void Place( Grid grid, Control control, int row, int col = 0 ) => grid.Children.Add( At( control, row, col ) );

    internal static Viewbox Glyph( string id, string? role = null )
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
            path.Classes.Add( StudioClasses.Prefixes.Icon + role );
        }

        return new Viewbox
        {
            Classes = { StudioClasses.Glyph },
            Child = path
        };
    }

    internal static StreamGeometry IconGeometry( string id ) => Icons.Value.Geometries.GetValueOrDefault( id, Icons.Value.Geometries[ "document" ] );

    /// <summary>Reads the icon grid, stroke width and geometries from the shared icon manifest.</summary>
    private static IconSet ReadIcons()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Icons/icons.json" ) );
        using var json = JsonDocument.Parse( stream );
        var root = json.RootElement;
        var geometries = root.GetProperty( "icons" ).EnumerateArray().ToDictionary( i => i.GetProperty( "id" ).GetString()!,
            i => StreamGeometry.Parse( string.Join( " ", i.GetProperty( "paths" ).EnumerateArray().Select( p => p.GetString() ) ) ) );
        return new( geometries, root.GetProperty( "grid" ).GetDouble(), root.GetProperty( "strokeWidth" ).GetDouble() );
    }
}
