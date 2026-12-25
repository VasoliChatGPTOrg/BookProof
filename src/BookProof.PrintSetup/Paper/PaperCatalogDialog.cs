using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The paper catalog behind "More paper sizes" (#415: "searchable categorized picker with exact dimensions, standard/region,
/// preview, orientation, custom format"; the V17 paper catalog). It lists every format under the heading of its standard, its
/// region or its trade, whatever printer is installed, narrows the list to one printer's papers when asked to, and takes a
/// person's own dimensions. It closes with the paper to use and itself changes only which formats are favorites.
/// </summary>
public sealed partial class PaperCatalogDialog : DialogView
{
    /// <summary>The longest edge that can be typed. It is over the limit of a custom size, so that a longer one is explained and not refused by the field.</summary>
    private const long LongestTypedMicrometers = 10 * PaperCatalog.MaximumEdgeMicrometers;

    /// <summary>A line of the list: a format, or the heading of its family, which cannot be selected.</summary>
    private sealed record Line( PaperFormat? Format, string Caption );

    private readonly PaperUnit _unit;
    private readonly IPaperFavorites _favorites;
    private readonly AvaloniaList<Line> _lines = [];
    private readonly SuppressionScope _showing = new();
    private readonly PaperSketch _sketch;
    private readonly TextBlock _name = ChromeText( "", StudioClasses.Strong );
    private readonly TextBlock _sizes = WrappedText( "" );
    private readonly TextBlock _about = WrappedText( "" );
    private readonly TextBlock _noMatch;
    private readonly TextBlock _limits;
    private PaperChoice _paper;

    public PaperCatalogDialog( PaperCatalogRequest request )
    {
        _unit = request.Unit;
        _favorites = request.Favorites;
        _printers = request.Printers;
        _paper = request.Current;
        Classes.Add( StudioClasses.PaperCatalogDialog );
        CanResize = true;
        Title = ControlsText.Format( PrintSetupText.PaperCatalogTitle, PrintRibbonCommands.TitleOf( request.Setting ) );
        Search = Forms.TextField( "PaperCatalogSearch", "", PrintSetupText.PaperPickerSearch );
        Search.PlaceholderText = PrintSetupText.PaperCatalogSearch;
        Formats = Forms.Register( "PaperCatalogFormats",
            new ListBox
            {
                ItemsSource = _lines,
                ItemTemplate = new FuncDataTemplate<Line?>( ( line, _ ) => Row( line ) )
            },
            PrintSetupText.PaperPickerFormats );
        Printers = Forms.ChoiceField( "PaperCatalogPrinter", PrinterOptions( [] ), null, PrintSetupText.PrintJobPrinter );
        Printers.IsVisible = false;
        _printerNote = Forms.Register( "PaperCatalogPrinterNote", WrappedText( "" ) );
        _printerNote.IsVisible = false;
        _noMatch = Forms.Register( "PaperCatalogNoMatch", WrappedText( "" ) );
        _sketch = new( _paper );
        Favorite = Forms.Register( "PaperCatalogFavorite", PrintSettingsPanel.IconToggle( "bookmark", PrintSetupText.PaperPickerFavorite ) );
        Portrait = Orientation( "PaperCatalogPortrait", PrintSetupText.PrintChoicePortrait );
        Landscape = Orientation( "PaperCatalogLandscape", PrintSetupText.PrintChoiceLandscape );
        CustomWidth = Forms.Register( "PaperCatalogWidth", LengthField.Create( _unit, 0, LongestTypedMicrometers ) );
        CustomHeight = Forms.Register( "PaperCatalogHeight", LengthField.Create( _unit, 0, LongestTypedMicrometers ) );
        _limits = Forms.Register( "PaperCatalogLimits",
            WrappedText( ControlsText.Format( PrintSetupText.PaperCatalogLimits,
                PaperUnits.FromMicrometers( PaperCatalog.MinimumEdgeMicrometers, _unit ),
                PaperUnits.FromMicrometers( PaperCatalog.MaximumEdgeMicrometers, _unit ),
                PaperUnits.Symbol( _unit ) ) ) );
        _limits.Classes.Add( StudioClasses.FileError );
        Use = Forms.PrimaryButton( PrintSetupText.PaperPickerApplyCustom, () => _paper );
        Content = Forms.PreviewForm( [ DialogTitle( Title ), Search, Printers, _printerNote ], Use, Body() );
        List();
        Search.TextChanged += ( _, _ ) => List();
        Search.KeyDown += ( _, pressed ) => pressed.Handled = pressed.Key == Key.Down && FocusFormats();
        Printers.SelectionChanged += ( _, _ ) => Events.Start( AskPrinterAsync );
        Formats.ContainerPrepared += ( _, prepared ) => Prepare( prepared.Container, _lines[ prepared.Index ] );
        Formats.SelectionChanged += ( _, _ ) => PickFormat();
        Formats.AddHandler( KeyDownEvent, UseOnEnter, RoutingStrategies.Tunnel );
        Formats.DoubleTapped += ( _, tapped ) =>
        {
            if ( ( tapped.Source as Visual )?.FindAncestorOfType<ListBoxItem>( true ) is not null )
            {
                Close( _paper );
            }
        };
        Favorite.IsCheckedChanged += ( _, _ ) => MarkFavorite();
        Landscape.IsCheckedChanged += ( _, _ ) => Turn();
        CustomWidth.ValueChanged += ( _, _ ) => TypeSize();
        CustomHeight.ValueChanged += ( _, _ ) => TypeSize();
        Opened += ( _, _ ) =>
        {
            Reveal();
            ( request.Start == PaperCatalogStart.CustomSize ? CustomWidth : ( Control ) Search ).Focus();
            Events.Start( ListPrintersAsync );
        };
    }

    public TextBox Search { get; }
    public ListBox Formats { get; }
    public ToggleButton Favorite { get; }
    public RadioButton Portrait { get; }
    public RadioButton Landscape { get; }

    /// <summary>The width as printed; a person's own dimensions are typed here and in the height.</summary>
    public NumericUpDown CustomWidth { get; }

    public NumericUpDown CustomHeight { get; }

    /// <summary>Closes the catalog with the shown paper; it waits while a search finds nothing and while the typed dimensions are no size.</summary>
    public Button Use { get; }

    /// <summary>The identifiers listed now, in order.</summary>
    public IReadOnlyList<string> Listed => [ .. _lines.Select( line => line.Format?.Id ).OfType<string>() ];

    /// <summary>The headings listed now, in order.</summary>
    public IReadOnlyList<string> Headings => [ .. _lines.Where( line => line.Format is null ).Select( line => line.Caption ) ];

    /// <summary>What the catalog says about the shown paper: its name, its exact dimensions, and what defines it.</summary>
    public ( string? Name, string? Sizes, string? About ) Shown => ( _name.Text, _sizes.Text, _about.Text );

    /// <summary>Why no paper can be used now, or null while one can.</summary>
    public string? Refusal => _noMatch.IsVisible && !Use.IsEnabled ? _noMatch.Text : _limits.IsVisible ? _limits.Text : null;

    /// <summary>The list over what is known about the selected paper, how it lies, and its dimensions, which can be typed.</summary>
    private Grid Body()
    {
        _sizes.Classes.Add( StudioClasses.Muted );
        _about.Classes.Add( StudioClasses.Muted );
        var about = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" ),
            Classes = { StudioClasses.PaperCatalogDetail },
            Children = { _sketch }
        };
        Place( about, new StackPanel
        {
            Children = { _name, _sizes, _about }
        }, 0, 1 );
        Place( about, Favorite, 0, 2 );
        var body = new Grid
        {
            RowDefinitions = new( "*,Auto,Auto,Auto,Auto" ),
            Classes = { StudioClasses.PaperCatalog },
            Children = { Formats, _noMatch }
        };
        Place( body, about, 1 );
        Place( body, Halves( Portrait, Landscape ), 2 );
        Place( body, Halves( Edge( PrintSetupText.PaperPickerCustomWidth, CustomWidth ), Edge( PrintSetupText.PaperPickerCustomHeight, CustomHeight ) ), 3 );
        Place( body, _limits, 4 );
        return body;

        Control Edge( string name, NumericUpDown field ) => Labeled( ControlsText.Format( PrintSetupText.LabelWithUnit, name, PaperUnits.Symbol( _unit ) ), field );
    }

    /// <summary>A line of two controls; how the paper lies and its two edges stand in the same columns.</summary>
    private static Grid Halves( Control first, Control second )
    {
        var line = new Grid
        {
            ColumnDefinitions = new( "*,*" ),
            Classes = { StudioClasses.PaperPickerLine },
            Children = { first }
        };
        Place( line, second, 0, 1 );
        return line;
    }

    private RadioButton Orientation( string name, string label ) => Forms.Register( name, new RadioButton
    {
        Content = label,
        GroupName = nameof( PaperCatalogDialog )
    } );

    private Control Row( Line? line )
    {
        // A recycled container is built once without its item.
        if ( line?.Format is not { } format )
            return FamilyHeading( line?.Caption ?? "" );

        var row = new Grid
        {
            ColumnDefinitions = new( "*,Auto" )
        };
        var name = Text( PaperText.Starred( format.Name, _favorites.Contains( format.Id ) ) );
        var mark = Text( PaperText.Mark( format ) ?? "", StudioClasses.Muted );
        mark.Classes.Add( StudioClasses.PaperMark );
        mark.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add( new TrimmingRow( mark, name, mark ) );
        Place( row, Text( PaperText.Size( format, _unit ), StudioClasses.Muted ), 0, 1 );
        return row;
    }

    /// <summary>The heading of a family; it has a color of its own, because its disabled line would fade it.</summary>
    private static TextBlock FamilyHeading( string family )
    {
        var heading = Text( family, StudioClasses.Strong );
        heading.Classes.Add( StudioClasses.Muted );
        return heading;
    }

    /// <summary>A heading takes neither the focus nor the selection, so the arrow keys pass over it.</summary>
    private static void Prepare( Control container, Line line )
    {
        container.IsEnabled = line.Format is not null;
        AutomationProperties.SetName( container, line.Caption );
    }

    private Line LineOf( PaperFormat format ) => new( format, PaperText.Listed( format, _unit, _favorites.Contains( format.Id ) ) );

    /// <summary>
    /// Lists what the search finds among the papers of the chosen printer, or among all. The paper that is shown stays while
    /// the search still finds it; otherwise the format whose name was typed is shown, or the first one found.
    /// </summary>
    private void List()
    {
        var query = Search.Text?.Trim() ?? "";
        var found = OfPrinter( PaperCatalog.Search( query, format => PaperText.Searchable( format, _unit ) ) );
        using ( _showing.Enter() )
        {
            _lines.Clear();
            _lines.AddRange( found.GroupBy( format => format.Family )
                .SelectMany( family => family.Select( LineOf ).Prepend( new( null, PaperText.Family( family.Key ) ) ) ) );
        }

        _noMatch.Text = NarrowedTo is { } printer
            ? ControlsText.Format( PrintSetupText.PaperCatalogPrinterNoMatch, printer.Name )
            : ControlsText.Format( PrintSetupText.PaperCatalogNoMatch, query );
        _noMatch.IsVisible = found.IsEmpty;
        if ( found.IsEmpty && query.Length > 0 )
        {
            Use.IsEnabled = false;
            return;
        }

        var kept = query.Length == 0 || found.Contains( _paper.Format ) ? _paper.Format : found[ 0 ];
        Show( _paper with
        {
            Format = PaperCatalog.Find( query ) is { } named && found.Contains( named ) ? named : kept
        } );
    }

    /// <summary>Shows a paper everywhere: in the list where it has a line, in the sketch and its description, and in the fields.</summary>
    private void Show( PaperChoice paper )
    {
        using var showing = _showing.Enter();
        _paper = _sketch.Paper = paper;
        Formats.SelectedItem = _lines.FirstOrDefault( line => line.Format == paper.Format );
        Reveal();
        _name.Text = PaperText.Name( paper.Format, _unit );
        _sizes.Text = PaperText.Sizes( paper, _unit );
        _about.Text = string.Join( ' ', PaperText.About( paper.Format ) );
        Favorite.IsChecked = _favorites.Contains( paper.Format.Id );
        Favorite.IsEnabled = !paper.Format.IsCustom;
        ( Portrait.IsChecked, Landscape.IsChecked ) = ( !paper.Landscape, paper.Landscape );
        CustomWidth.ShowLength( paper.WidthMicrometers, _unit );
        CustomHeight.ShowLength( paper.HeightMicrometers, _unit );
        ( Use.IsEnabled, _limits.IsVisible ) = ( true, false );
    }

    private void Reveal()
    {
        if ( Formats.SelectedItem is { } selected )
        {
            Formats.ScrollIntoView( selected );
        }
    }

    /// <summary>Moves the focus from the search to the shown format, or to the first one below its heading where the shown paper has no line; false while nothing is listed.</summary>
    private bool FocusFormats()
    {
        var index = Math.Max( Formats.SelectedIndex, 1 );
        Formats.ScrollIntoView( index );
        return Formats.ContainerFromIndex( index )?.Focus( NavigationMethod.Directional ) == true;
    }

    /// <summary>Enter on the selected size uses it; the list alone would only select it again.</summary>
    private void UseOnEnter( object? sender, KeyEventArgs pressed )
    {
        if ( pressed is not { Key: Key.Enter, KeyModifiers: KeyModifiers.None } || Formats.SelectedItem is null )
            return;

        pressed.Handled = true;
        Close( _paper );
    }

    private void PickFormat()
    {
        if ( !_showing.Suppressed && Formats.SelectedItem is Line { Format: { } format } )
        {
            Show( _paper with
            {
                Format = format
            } );
        }
    }

    private void Turn()
    {
        if ( !_showing.Suppressed )
        {
            Show( _paper with
            {
                Landscape = Landscape.IsChecked == true
            } );
        }
    }

    /// <summary>Takes the typed dimensions as printed: the longer one across is a landscape paper, and a format that has them is found by them.</summary>
    private void TypeSize()
    {
        if ( _showing.Suppressed )
            return;

        if ( CustomWidth.Length( _unit ) is { } width && CustomHeight.Length( _unit ) is { } height && PaperCatalog.IsCustomSize( width, height ) )
        {
            Show( new( PaperCatalog.Custom( width, height ), width == height ? _paper.Landscape : width > height ) );
        }
        else
        {
            ( Use.IsEnabled, _limits.IsVisible ) = ( false, true );
        }
    }

    /// <summary>Marks or unmarks the shown format; its line keeps its place under its heading.</summary>
    private void MarkFavorite()
    {
        if ( _showing.Suppressed )
            return;

        var format = _paper.Format;
        _favorites.SetFavorite( format.Id, Favorite.IsChecked == true );
        if ( _lines.FirstOrDefault( line => line.Format == format ) is { } listed )
        {
            using var showing = _showing.Enter();
            _lines[ _lines.IndexOf( listed ) ] = LineOf( format );
        }

        Show( _paper );
    }
}
