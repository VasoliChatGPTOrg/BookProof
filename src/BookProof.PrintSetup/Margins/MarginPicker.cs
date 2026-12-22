using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The editor of the margin setting (#416): the presets with their sketches, names and exact edges, and the four edges
/// themselves, typed in the profile's unit. An edited edge states custom margins, or the preset that has exactly those
/// edges. The edges a person leaves alone keep their whole micrometers in every unit, and nothing is clamped: a text the
/// profile file holds that names no margins stays listed as it is, beside the edges the print uses instead. A proportional
/// preset shows the lengths it has on the profile's page; where one is wider than custom margins may be, as on a poster,
/// the edges can be read but not edited, because no value could state the result.
/// </summary>
public sealed class MarginPicker
{
    private const string EdgeFormat = "0.###";

    private readonly PaperUnit _unit;
    private readonly Func<PrintPageSize> _page;
    private readonly Action<PrintSettingValue> _state;
    private readonly SuppressionScope _showing = new();
    private readonly TextBlock _rightLabel = Text( "", StudioClasses.Muted );
    private readonly TextBlock _leftLabel = Text( "", StudioClasses.Muted );
    private readonly TextBlock _limit;
    private readonly Grid _edges;
    private string _value;
    private PrintMarginPreset _margins = PrintMargins.Default;

    internal MarginPicker( string value, PaperUnit unit, Func<PrintPageSize> page, Action<PrintSettingValue> state )
    {
        _value = value;
        _unit = unit;
        _page = page;
        _state = state;
        Presets = new()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,

            // A recycled container is built once without its item. The closed list shows the name; the edges stand below it.
            ItemTemplate = new FuncDataTemplate<ViewChoice<string>?>( ( choice, _ ) => choice is null ? new Panel() : Preset( choice.Value ) ),
            SelectionBoxItemTemplate = new FuncDataTemplate<ViewChoice<string>?>( ( choice, _ ) => ChromeText( choice is null ? "" : NameOf( choice.Value ) ) )
        };
        Describe( Presets, PrintSetupText.PrintMarginPresets );
        ( Top, Right, Bottom, Left ) = ( Edge(), Edge(), Edge(), Edge() );
        Mirrored = new()
        {
            Content = PrintSetupText.PrintMarginMirror
        };
        _edges = new()
        {
            ColumnDefinitions = new( "*,*" ),
            RowDefinitions = new( "Auto,Auto" ),
            Classes = { StudioClasses.PaperPickerLine },
            Children =
            {
                Labelled( Text( EdgeName( PrintSetupText.PrintMarginTop ), StudioClasses.Muted ), Top )
            }
        };
        Place( _edges, Labelled( Text( EdgeName( PrintSetupText.PrintMarginBottom ), StudioClasses.Muted ), Bottom ), 0, 1 );
        Place( _edges, Labelled( _leftLabel, Left ), 1 );
        Place( _edges, Labelled( _rightLabel, Right ), 1, 1 );
        Describe( Top, EdgeName( PrintSetupText.PrintMarginTop ) );
        Describe( Bottom, EdgeName( PrintSetupText.PrintMarginBottom ) );
        _limit = Text( ControlsText.Format( PrintSetupText.PrintMarginEdgeLimit, PaperUnits.FromMicrometers( PrintMargins.MaximumCustomEdgeMicrometers, _unit ), PaperUnits.Symbol( _unit ) ),
            StudioClasses.Muted );
        _limit.TextWrapping = TextWrapping.Wrap;
        Root = new()
        {
            Classes = { StudioClasses.PaperPicker },
            Children = { Presets, _edges, Mirrored, _limit }
        };
        Show();
        Presets.SelectionChanged += ( _, _ ) => Pick();
        Top.ValueChanged += ( _, _ ) => EditEdge( Top, ( margins, edge ) => margins with
        {
            Top = edge
        } );
        Right.ValueChanged += ( _, _ ) => EditEdge( Right, ( margins, edge ) => margins with
        {
            Right = edge
        } );
        Bottom.ValueChanged += ( _, _ ) => EditEdge( Bottom, ( margins, edge ) => margins with
        {
            Bottom = edge
        } );
        Left.ValueChanged += ( _, _ ) => EditEdge( Left, ( margins, edge ) => margins with
        {
            Left = edge
        } );
        Mirrored.IsCheckedChanged += ( _, _ ) => StateEdges( _margins with
        {
            Mirrored = Mirrored.IsChecked == true
        } );
    }

    public StackPanel Root { get; }
    public ComboBox Presets { get; }
    public NumericUpDown Top { get; }

    /// <summary>The right edge, or the outside one of mirrored margins.</summary>
    public NumericUpDown Right { get; }

    public NumericUpDown Bottom { get; }

    /// <summary>The left edge, or the inside one of mirrored margins.</summary>
    public NumericUpDown Left { get; }

    public CheckBox Mirrored { get; }

    /// <summary>Why the edges cannot be edited, or null where they can.</summary>
    public string? Limit => _limit.IsVisible ? _limit.Text : null;

    /// <summary>The names the two side edges have now, as their fields show them.</summary>
    public ( string? Left, string? Right ) SideNames => ( _leftLabel.Text, _rightLabel.Text );

    private NumericUpDown Edge() => new()
    {
        Minimum = 0,
        Maximum = PaperUnits.FromMicrometers( PrintMargins.MaximumCustomEdgeMicrometers, _unit ),

        // A tenth of an inch or of a centimetre and a whole millimetre, point or pica: the same order of length.
        Increment = _unit is PaperUnit.Inch or PaperUnit.Centimeter ? 0.1m : 1,
        FormatString = EdgeFormat,
        ShowButtonSpinner = false,
        MinWidth = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static StackPanel Labelled( TextBlock label, Control field ) => new()
    {
        Children = { label, field }
    };

    private string EdgeName( string edge ) => ControlsText.Format( PrintSetupText.LabelWithUnit, edge, PaperUnits.Symbol( _unit ) );

    /// <summary>A listed margin: its sketch, name and exact edges, or the text itself where it names no margins.</summary>
    private Control Preset( string value ) => PrintMargins.Find( value ) is { } margins ? MarginRow( margins, _unit, _page ) : Text( value );

    /// <summary>One set of margins as the lists show it: the sketch beside the name and the exact edges in their order; the item's own name says which edge is which.</summary>
    internal static Grid MarginRow( PrintMarginPreset margins, PaperUnit unit, Func<PrintPageSize> page )
    {
        var name = Text( PrintSettingText.MarginName( margins ) );
        var edges = Text( PrintSettingText.MarginEdgesInOrder( margins, unit ), StudioClasses.Muted );
        edges.TextWrapping = TextWrapping.Wrap;
        var row = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            ColumnSpacing = StudioLayout.Number( "PrintMargins.SketchGap" ),
            Children = { new MarginSketch( margins, page ) }
        };
        Place( row, new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { name, edges }
        }, 0, 1 );
        return row;
    }

    private static string NameOf( string value ) => PrintMargins.Find( value ) is { } margins ? PrintSettingText.MarginName( margins ) : value;

    private ViewChoice<string> Choice( string value ) => new( value, PrintMargins.Find( value ) is { } margins ? PrintSettingText.Margins( margins, _unit ) : value );

    /// <summary>Lists the presets, with the stated value first where it is none of them, and shows the edges the print uses on the page as it is now.</summary>
    internal void Show()
    {
        using var showing = _showing.Enter();
        _margins = OnPage( PrintMargins.Find( _value ) ?? PrintMargins.Default );
        var listed = PrintMargins.All.Select( preset => preset.Id );
        var choices = ( PrintMargins.All.Any( preset => preset.Id == _value ) ? listed : listed.Prepend( _value ) ).Select( Choice ).ToArray();
        Presets.ItemsSource = choices;
        Presets.SelectedItem = choices.First( choice => choice.Value == _value );
        ShowEdge( Top, _margins.Top );
        ShowEdge( Right, _margins.Right );
        ShowEdge( Bottom, _margins.Bottom );
        ShowEdge( Left, _margins.Left );
        Mirrored.IsChecked = _margins.Mirrored;
        var editable = _margins.Widest <= PrintMargins.MaximumCustomEdgeMicrometers;
        ( _edges.IsEnabled, Mirrored.IsEnabled, _limit.IsVisible ) = ( editable, editable, !editable );
        ( _leftLabel.Text, _rightLabel.Text ) = _margins.Mirrored
            ? ( EdgeName( PrintSetupText.PrintMarginInside ), EdgeName( PrintSetupText.PrintMarginOutside ) )
            : ( EdgeName( PrintSetupText.PrintMarginLeft ), EdgeName( PrintSetupText.PrintMarginRight ) );
        Describe( Left, _leftLabel.Text );
        Describe( Right, _rightLabel.Text );
    }

    private PrintMarginPreset OnPage( PrintMarginPreset margins )
    {
        var page = _page();
        return margins.On( page.WidthMicrometers, page.HeightMicrometers );
    }

    /// <summary>Shows an edge unless its field already holds that length, so that the text being typed is never rewritten.</summary>
    private void ShowEdge( NumericUpDown field, long micrometers )
    {
        if ( field.Value is not { } shown || PaperUnits.ToMicrometers( shown, _unit ) != micrometers )
        {
            field.Value = PaperUnits.FromMicrometers( micrometers, _unit );
        }
    }

    private void Pick()
    {
        if ( _showing.Suppressed || Presets.SelectedItem is not ViewChoice<string> chosen || chosen.Value == _value )
            return;
        Presets.AfterDropDownCloses( () => Choose( chosen.Value ) );
    }

    private void EditEdge( NumericUpDown field, Func<PrintMarginPreset, long, PrintMarginPreset> change )
    {
        if ( field.Value is { } typed )
        {
            StateEdges( change( _margins, PaperUnits.ToMicrometers( typed, _unit ) ) );
        }
    }

    /// <summary>States edges by the preset that has exactly them, or as custom margins.</summary>
    private void StateEdges( PrintMarginPreset edges )
    {
        if ( _showing.Suppressed || edges == _margins )
            return;
        var preset = PrintMargins.All.FirstOrDefault( preset => edges with
        {
            Id = preset.Id
        } == OnPage( preset ) );
        Choose( preset?.Id ?? PrintMargins.Custom( edges.Top, edges.Right, edges.Bottom, edges.Left, edges.Mirrored ) );
    }

    private void Choose( string value )
    {
        _value = value;
        Show();
        _state( PrintSettingValue.Of( value ) );
    }
}
