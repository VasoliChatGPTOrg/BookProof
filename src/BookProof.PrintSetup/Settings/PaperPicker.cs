using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The editor of a paper setting: the catalog narrowed by a search, favorites listed first, and custom dimensions typed
/// in the profile's unit. It states a value only when a person picks a format or applies a custom size; searching,
/// marking a favorite and typing dimensions change nothing in the profile.
/// </summary>
public sealed class PaperPicker
{
    /// <summary>The step of the custom dimension fields in the profile's unit.</summary>
    private const decimal CustomSizeIncrement = 1;

    private readonly IPaperFavorites _favorites;
    private readonly PaperUnit _unit;
    private readonly Action<PrintSettingValue> _state;
    private readonly SuppressionScope _listing = new();
    private string _value;

    internal PaperPicker( string value, PaperUnit unit, IPaperFavorites favorites, Action<PrintSettingValue> state )
    {
        _value = value;
        _unit = unit;
        _favorites = favorites;
        _state = state;
        Search = new TextBox
        {
            PlaceholderText = PrintSetupText.PaperPickerSearch
        };
        Describe( Search, PrintSetupText.PaperPickerSearch );
        Favorite = new ToggleButton
        {
            Content = Glyph( "bookmark" ),
            Classes = { StudioClasses.CommandSurface, StudioClasses.IconCommand }
        };
        Describe( Favorite, PrintSetupText.PaperPickerFavorite );
        Formats = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Describe( Formats, PrintSetupText.PaperPickerFormats );
        CustomWidth = CustomEdge( PrintSetupText.PaperPickerCustomWidth );
        CustomHeight = CustomEdge( PrintSetupText.PaperPickerCustomHeight );
        ApplyCustom = new Button
        {
            Content = PrintSetupText.PaperPickerApplyCustom,
            Classes = { StudioClasses.CommandSurface, StudioClasses.Command }
        };
        var searchLine = new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.PaperPickerLine },
            Children = { Search }
        };
        Place( searchLine, Favorite, 0, 1 );
        var customLine = new Grid
        {
            ColumnDefinitions = new( "*,Auto,*,Auto" ),
            Classes = { StudioClasses.PaperPickerLine },
            Children = { CustomWidth }
        };
        Place( customLine, Text( PrintSetupText.PaperPickerBy, StudioClasses.Muted ), 0, 1 );
        Place( customLine, CustomHeight, 0, 2 );
        Place( customLine, Text( PaperUnits.Symbol( _unit ), StudioClasses.Muted ), 0, 3 );
        Root = new StackPanel
        {
            Classes = { StudioClasses.PaperPicker },
            Children = { searchLine, Formats, customLine, ApplyCustom }
        };
        List();
        ShowCustomSize();
        Search.TextChanged += ( _, _ ) => List();
        Formats.SelectionChanged += ( _, _ ) => Pick();
        Favorite.IsCheckedChanged += ( _, _ ) => MarkFavorite();
        ApplyCustom.Click += ( _, _ ) => StateCustomSize();
    }

    public StackPanel Root { get; }
    public TextBox Search { get; }
    public ToggleButton Favorite { get; }
    public ComboBox Formats { get; }
    public NumericUpDown CustomWidth { get; }
    public NumericUpDown CustomHeight { get; }
    public Button ApplyCustom { get; }

    /// <summary>The identifiers listed now, in order.</summary>
    public IReadOnlyList<string> Listed => [ .. Formats.Items.OfType<ViewChoice<string>>().Select( choice => choice.Value ) ];

    private NumericUpDown CustomEdge( string name )
    {
        var edge = new NumericUpDown
        {
            Minimum = PaperUnits.FromMicrometers( PaperCatalog.MinimumEdgeMicrometers, _unit ),
            Maximum = PaperUnits.FromMicrometers( PaperCatalog.MaximumEdgeMicrometers, _unit ),
            Increment = CustomSizeIncrement,
            ShowButtonSpinner = false,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Describe( edge, ControlsText.Format( PrintSetupText.LabelWithUnit, name, PaperUnits.Symbol( _unit ) ) );
        return edge;
    }

    /// <summary>Lists the formats the search finds, favorites first, and the current format even when the search leaves it out.</summary>
    private void List()
    {
        using ( _listing.Enter() )
        {
            var found = PaperCatalog.Search( Search.Text ?? "" )
                .OrderBy( format => _favorites.Contains( format.Id ) ? 0 : 1 )
                .ToList();
            if ( PaperCatalog.Resolve( _value ) is { } current && found.All( format => format.Id != current.Id ) )
            {
                found.Insert( 0, current );
            }

            var choices = found.Select( format => new ViewChoice<string>( format.Id, PrintSettingText.Paper( format, _unit, _favorites.Contains( format.Id ) ) ) ).ToArray();
            Formats.ItemsSource = choices;
            Formats.SelectedItem = choices.FirstOrDefault( choice => choice.Value == _value );
            Favorite.IsChecked = _favorites.Contains( _value );
            Favorite.IsEnabled = PaperCatalog.Resolve( _value ) is { IsCustom: false };
        }
    }

    private void ShowCustomSize()
    {
        if ( PaperCatalog.Resolve( _value ) is not { } format )
            return;
        CustomWidth.Value = PaperUnits.FromMicrometers( format.WidthMicrometers, _unit );
        CustomHeight.Value = PaperUnits.FromMicrometers( format.HeightMicrometers, _unit );
    }

    private void Pick()
    {
        if ( _listing.Suppressed || Formats.SelectedItem is not ViewChoice<string> chosen || chosen.Value == _value )
            return;
        Choose( chosen.Value );
    }

    /// <summary>States the typed dimensions: a catalog format when one has them, otherwise a custom size.</summary>
    private void StateCustomSize()
    {
        if ( CustomWidth.Value is not { } width || CustomHeight.Value is not { } height )
            return;
        var ( widthMicrometers, heightMicrometers ) = ( PaperUnits.ToMicrometers( width, _unit ), PaperUnits.ToMicrometers( height, _unit ) );
        if ( PaperCatalog.IsCustomSize( widthMicrometers, heightMicrometers ) )
        {
            Choose( PaperCatalog.Custom( widthMicrometers, heightMicrometers ).Id );
        }
    }

    private void Choose( string id )
    {
        _value = id;
        List();
        ShowCustomSize();
        _state( PrintSettingValue.Of( id ) );
    }

    private void MarkFavorite()
    {
        if ( _listing.Suppressed )
            return;
        _favorites.SetFavorite( _value, Favorite.IsChecked == true );
        List();
    }
}
