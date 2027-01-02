using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Issue #399, section 2: every variant of the shared ribbon and panel controls in every state it supports. The controls come from the
/// production factories, so the sheet shows what a module gets. It is a test surface and no part of the application.
/// </summary>
internal sealed class ComponentCatalog
{
    private const double SheetWidth = 1200;
    private const double SheetHeight = 760;
    private const double StateWidth = 130;
    private const double RowPadding = 4;
    /// <summary>A width at which the strip collapses its groups and offers the rest under More groups.</summary>
    private const double NarrowStrip = 260;

    private readonly Dictionary<( string Variant, string State ), Control> _samples = [];
    private readonly RibbonControlFactory _factory = new( new SampleHost(), new( [], [], tab => tab.ToString() ) );

    private static ImmutableArray<string> States { get; } = [ "Normal", "Hover", "Pressed", "Focused", "Checked", "Disabled" ];

    internal Window Window { get; }

    internal IReadOnlyDictionary<( string Variant, string State ), Control> Samples => _samples;

    internal ComponentCatalog()
    {
        var sheet = new Grid
        {
            ColumnDefinitions = new( "210," + string.Join( ",", States.Select( _ => StateWidth ) ) ),
            RowDefinitions = new( string.Join( ",", Enumerable.Repeat( "Auto", Variants().Length + 1 ) ) )
        };
        foreach ( var ( column, state ) in States.Index() )
        {
            StudioControls.Place( sheet, StudioControls.Text( state, StudioClasses.Muted ), 0, column + 1 );
        }

        foreach ( var ( row, ( variant, create ) ) in Variants().Index() )
        {
            StudioControls.Place( sheet, StudioControls.Text( variant ), row + 1 );
            foreach ( var ( column, state ) in States.Index() )
            {
                var sample = create();
                if ( state == "Checked" && sample is not ToggleButton )
                    continue;
                sample.HorizontalAlignment = HorizontalAlignment.Left;
                sample.Margin = new( 0, RowPadding );
                sample.IsEnabled = state != "Disabled";
                _samples[ ( variant, state ) ] = sample;
                // The geometry of ribbon commands belongs to the content of a group.
                StudioControls.Place( sheet, variant.StartsWith( "Ribbon", StringComparison.Ordinal ) ? InGroup( sample ) : sample, row + 1, column + 1 );
            }
        }

        Window = new()
        {
            Width = SheetWidth,
            Height = SheetHeight,
            Title = "Component catalog",
            Classes = { StudioClasses.Studio },
            Content = new StackPanel
            {
                Margin = new( 16 ),
                Spacing = 8,
                Children = { sheet, Strip( double.NaN ), Strip( NarrowStrip ) }
            }
        };
        return;

        static Grid InGroup( Control sample ) => new()
        {
            Classes = { StudioClasses.RibbonContent },
            Children = { sample }
        };
    }

    /// <summary>
    /// Shows the states that a pointer or the keyboard gives. A split button is pointed at by its main half. Only one control can have
    /// the focus, so every sample of that state shows the ring that the keyboard would bring.
    /// </summary>
    internal void ShowStates()
    {
        foreach ( var ( ( _, state ), sample ) in _samples )
        {
            if ( sample is ToggleButton toggle && state == "Checked" )
            {
                toggle.IsChecked = true;
            }

            if ( state == "Focused" && sample.FocusAdorner?.Build() is { } ring )
            {
                AdornerLayer.SetAdorner( sample, ring );
            }

            var pointed = sample is SplitButton ? sample.GetVisualDescendants().OfType<Button>().First() : sample;
            string[] classes = state switch
            {
                "Hover" => [ ":pointerover" ],
                "Pressed" => [ ":pointerover", ":pressed" ],
                "Focused" => [ ":focus", ":focus-visible" ],
                _ => []
            };
            foreach ( var name in classes )
            {
                ( ( IPseudoClasses ) pointed.Classes ).Set( name, true );
            }
        }
    }

    private ( string Name, Func<Control> Create )[] Variants() =>
    [
        ( "Ribbon, large", () => Ribbon( RibbonCommandSize.Large ) ),
        ( "Ribbon, large toggle", () => Ribbon( RibbonCommandSize.Large, true ) ),
        ( "Ribbon, compact", () => Ribbon( RibbonCommandSize.Small ) ),
        ( "Ribbon, compact toggle", () => Ribbon( RibbonCommandSize.Small, true ) ),
        ( "Ribbon, icon only", () => Ribbon( RibbonCommandSize.Icon ) ),
        ( "Ribbon, icon only toggle", () => Ribbon( RibbonCommandSize.Icon, true ) ),
        ( "Ribbon, primary", () => _factory.CreateRibbonControl( new RibbonButton( "sample", "Validate", "accept", RibbonCommandSize.Small, Primary: true ) ) ),
        ( "Ribbon, check box", () => _factory.CreateRibbonControl( new RibbonCheckBox( "sample", "Page marks" ) ) ),
        ( "Ribbon, menu", () => _factory.CreateRibbonControl( new RibbonChoiceMenu( "Insert", "document", Choices ) ) ),
        ( "Ribbon, icon menu", () => _factory.CreateRibbonControl( new RibbonChoiceMenu( "Insert", "document", Choices )
        {
            ShowLabel = false
        } ) ),
        ( "Ribbon, split button", () => _factory.CreateRibbonControl( new RibbonSplitButton( "sample", "Paste", "document", Choices ) ) ),
        ( "Ribbon, value list", () => _factory.CreateRibbonControl( new RibbonValueList( "Size", () => [ ( "12 pt", "chosen" ) ] ) ) ),
        ( "Panel, text field", () => StudioControls.Field( "Search" ) ),
        ( "Panel, choice", () => StudioControls.Choice( "Severity", "All", "Errors" ) )
    ];

    private static ImmutableArray<( string Label, string Id )> Choices => [ ( "First", "first" ), ( "Second", "second" ) ];

    private Control Ribbon( RibbonCommandSize size, bool checkable = false ) =>
        _factory.CreateRibbonControl( new RibbonButton( "sample", "Search", "search", size, checkable ) );

    /// <summary>A gallery and two groups in a strip, which collapses them when it is narrow.</summary>
    private RibbonStrip Strip( double width )
    {
        var cards = StudioControls.Row( [ .. Enumerable.Range( 1, 6 ).Select( number => new Button
        {
            Content = "Style " + number,
            Classes = { StudioClasses.Command }
        } ) ] );
        var strip = new RibbonStrip
        {
            Width = width,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        strip.Children.AddRange( [
            RibbonControls.Group( "Search", 1, Ribbon( RibbonCommandSize.Large ), Ribbon( RibbonCommandSize.Icon ) ),
            RibbonControls.Group( "Gallery", 2, RibbonGallery.Create( cards, "All styles", _ => new Border(), () =>
            {
            } ) ),
            RibbonControls.Group( "Insert", 3, _factory.CreateRibbonControl( new RibbonSplitButton( "sample", "Paste", "document", Choices ) ) )
        ] );
        return strip;
    }

    /// <summary>Builds commands as the application does, without a book, a command router or a saved state.</summary>
    private sealed class SampleHost : IRibbonControlHost
    {
        private readonly CommandControls _commands = new( [], _ => null, ImmutableHashSet<string>.Empty, "", () => false, ( _, _ ) =>
        {
        }, _ =>
        {
        } );

        public RibbonChoiceValues Values { get; } = new();

        public Control Field( RibbonItem item ) => throw new NotSupportedException( "The catalog shows shared controls, not the fields of a feature: " + item );

        public Button Command( string id, string label, string? icon, bool checkable ) => _commands.Create( id, label, icon, checkable: checkable );

        public Button Icon( RibbonButton button )
        {
            var command = Command( button.Id, button.Label, button.Icon, button.Checkable );
            command.Content = StudioControls.Glyph( button.Icon );
            command.Classes.Add( StudioClasses.IconCommand );
            return command;
        }

        public Button Named( string name, Button button ) => button;

        public Button Decorate( string id, Button button ) => button;

        public string? Help( string id ) => null;

        public string Tip( string id, string name ) => name;

        public string? Unavailable( string id ) => null;

        public ( bool Selected, bool Independent )? Choice( string id ) => ( id == "chosen", false );

        public void Track( string id, Control control )
        {
        }

        public void Start( string id )
        {
        }
    }
}
