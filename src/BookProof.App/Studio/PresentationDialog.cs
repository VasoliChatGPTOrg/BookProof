using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

internal sealed record PresentationChoice( DocumentPresentation Paper, double Zoom );
internal sealed class PresentationDialog:StudioDialog
{
    private readonly Dictionary<string, NumericUpDown> _fields = [];
    private readonly CheckBox _fit;
    private readonly TextBlock _error;
    private readonly Button _apply;
    internal PresentationDialog( DocumentPresentation paper, double zoom )
    {
        Title = "Document view preferences";
        Width = 560;
        Height = 640;
        MinHeight = 480;
        CanResize = true;
        var form = new StackPanel
        {
            Margin = new Thickness( 24 ),
            Spacing = 12
        };
        form.Children.Add( new TextBlock
        {
            Text = "Document view preferences",
            FontSize = 22
        } );
        form.Children.Add( new TextBlock
        {
            Text = "Active book source only. View pixels control reading geometry, not printed page labels or exported CSS.",
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( Pair( "Paper width", Number( "Width", 240, 2400 ), "Paper height", Number( "Height", 240, 3600 ), 16, 4 ) );
        form.Children.Add( Pair( "Top margin", Number( "Top", 0, 1080 ), "Bottom margin", Number( "Bottom", 0, 1080 ), 16, 4 ) );
        form.Children.Add( Pair( "Left margin", Number( "Left", 0, 720 ), "Right margin", Number( "Right", 0, 720 ), 16, 4 ) );
        form.Children.Add( Pair( "Reading zoom (%)", Number( "Zoom", 10, 500 ), "Units", new TextBlock
        {
            Text = "View pixels"
        }, 16, 4 ) );
        _fit = Register( "PresentationFit", new CheckBox
        {
            Content = "Reflow paper to pane width"
        } );
        form.Children.Add( _fit );
        form.Children.Add( new TextBlock
        {
            Text = "Reflow wraps text within the pane. Fixed paper width allows horizontal scrolling. Code and PDF retain their own layouts.",
            TextWrapping = TextWrapping.Wrap
        } );
        _error = Register( "PresentationError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( _error );
        _apply = Register( "PresentationApply", new Button
        {
            Content = "Apply view",
            IsDefault = true,
            Classes =
            {
                "studio-primary"
            }
        } );
        var reset = Register( "PresentationReset", new Button
        {
            Content = "Reset paper and zoom"
        } );
        var cancel = CancelButton();
        reset.Click += ( _, _ ) => Load( new(), 1 );
        _apply.Click += ( _, _ ) => Close( Choice() );
        var root = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Margin = new Thickness( 24 ),
            RowSpacing = 12
        };
        form.Margin = new Thickness( 0 );
        root.Children.Add( new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        } );
        StudioControls.Place( root, StudioControls.Row( reset, cancel, _apply ), 1 );
        Content = root;
        foreach ( var field in _fields.Values )
        {
            field.ValueChanged += ( _, _ ) => Validate();
        }

        Load( paper, zoom );
    }
    private NumericUpDown Number( string name, decimal min, decimal max )
    {
        var field = Register( "Presentation" + name, new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Increment = 1,
            ShowButtonSpinner = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        AutomationProperties.SetName( field, name + " view preference" );
        _fields[ name ] = field;
        return field;
    }

    private double Value( string key ) => ( double ) ( _fields[ key ].Value ?? 0 );
    private PresentationChoice Choice() => new( new()
    {
        Width = Value( "Width" ),
        Height = Value( "Height" ),
        Top = Value( "Top" ),
        Bottom = Value( "Bottom" ),
        Left = Value( "Left" ),
        Right = Value( "Right" ),
        FitToPane = _fit.IsChecked == true
    },
Value( "Zoom" ) / 100 );
    private void Load( DocumentPresentation paper, double zoom )
    {
        var values = new Dictionary<string, double>
        {
            [ "Width" ] = paper.Width,
            [ "Height" ] = paper.Height,
            [ "Top" ] = paper.Top,
            [ "Bottom" ] = paper.Bottom,
            [ "Left" ] = paper.Left,
            [ "Right" ] = paper.Right,
            [ "Zoom" ] = zoom * 100
        };
        foreach ( var pair in values )
        {
            _fields[ pair.Key ].Value = ( decimal ) pair.Value;
        }

        _fit.IsChecked = paper.FitToPane;
        Validate();
    }
    private void Validate()
    {
        var ready = _fields.Values.All( v => v.Value != null ) && Value( "Top" ) <= Value( "Height" ) * .3 && Value( "Bottom" ) <= Value( "Height" ) * .3 && Value( "Left" ) <= Value( "Width" ) * .3 && Value( "Right" ) <= Value( "Width" ) * .3;
        _apply.IsEnabled = ready;
        _error.Text = ready ? "":"Each margin must be at most 30% of its paper dimension.";
    }
}
