using Avalonia.Automation;
using Avalonia.Layout;

namespace BookProof.App.Dialogs;

internal sealed record PresentationChoice( DocumentPresentation Paper, double Zoom );

internal sealed class PresentationDialog : StudioDialog
{
    private const string ZoomField = "Zoom";

    private readonly Dictionary<string, NumericUpDown> _fields = [];
    private readonly CheckBox _fit;
    private readonly TextBlock _error;
    private readonly Button _apply;

    internal PresentationDialog( DocumentPresentation paper, double zoom )
    {
        Classes.Add( "studio-presentation-dialog" );
        Title = UiText.DocumentViewPreferences2;
        CanResize = true;
        var form = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        form.Children.Add( new TextBlock
        {
            Text = UiText.DocumentViewPreferences2,
            FontSize = 22
        } );
        form.Children.Add( new TextBlock
        {
            Text = UiText.ActiveBookSourceOnlyViewPixelsControlReadingGeometry,
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( Pair( UiText.PaperWidth,
            Number( nameof( DocumentPresentation.Width ), UiText.PaperWidth, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumWidth ),
            UiText.PaperHeight,
            Number( nameof( DocumentPresentation.Height ), UiText.PaperHeight, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumHeight ),
            16,
            4 ) );
        form.Children.Add( Pair( UiText.TopMargin,
            Number( nameof( DocumentPresentation.Top ), UiText.TopMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ),
            UiText.BottomMargin,
            Number( nameof( DocumentPresentation.Bottom ), UiText.BottomMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ),
            16,
            4 ) );
        form.Children.Add( Pair( UiText.LeftMargin,
            Number( nameof( DocumentPresentation.Left ), UiText.LeftMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ),
            UiText.RightMargin,
            Number( nameof( DocumentPresentation.Right ), UiText.RightMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ),
            16,
            4 ) );
        form.Children.Add( Pair( UiText.ReadingZoomPercent,
            Number( ZoomField, UiText.ReadingZoomPercent, ( decimal ) DocumentViewState.MinimumZoom * DocumentViewState.PercentScale, ( decimal ) DocumentViewState.MaximumZoom * DocumentViewState.PercentScale ),
            UiText.Units,
            new TextBlock
            {
                Text = UiText.ViewPixels
            },
            16,
            4 ) );
        _fit = Register( "PresentationFit", new CheckBox
        {
            Content = UiText.ReflowPaperToPaneWidth
        } );
        form.Children.Add( _fit );
        form.Children.Add( new TextBlock
        {
            Text = UiText.ReflowWrapsTextWithinThePaneFixedPaperWidth,
            TextWrapping = TextWrapping.Wrap
        } );
        _error = Register( "PresentationError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( _error );
        _apply = Register( "PresentationApply", new Button
        {
            Content = UiText.ApplyView,
            IsDefault = true,
            Classes = { "studio-primary" }
        } );
        var reset = Register( "PresentationReset", new Button
        {
            Content = UiText.ResetPaperAndZoom
        } );
        var cancel = CancelButton();
        reset.Click += ( _, _ ) => Load( new(), DocumentViewState.DefaultZoom );
        _apply.Click += ( _, _ ) => Close( Choice() );
        var root = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Classes = { "studio-dialog-content" }
        };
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

    private NumericUpDown Number( string name, string label, decimal min, decimal max )
    {
        var field = Register( "Presentation" + name, new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Increment = 1,
            ShowButtonSpinner = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        AutomationProperties.SetName( field, UiText.Format( UiText.ViewPreference, label ) );
        _fields[ name ] = field;
        return field;
    }

    private double Value( string key ) => ( double ) ( _fields[ key ].Value ?? 0 );

    private PresentationChoice Choice() => new( new()
    {
        Width = Value( nameof( DocumentPresentation.Width ) ),
        Height = Value( nameof( DocumentPresentation.Height ) ),
        Top = Value( nameof( DocumentPresentation.Top ) ),
        Bottom = Value( nameof( DocumentPresentation.Bottom ) ),
        Left = Value( nameof( DocumentPresentation.Left ) ),
        Right = Value( nameof( DocumentPresentation.Right ) ),
        FitToPane = _fit.IsChecked == true
    },
        Value( ZoomField ) / DocumentViewState.PercentScale );

    private void Load( DocumentPresentation paper, double zoom )
    {
        var values = new Dictionary<string, double>
        {
            [ nameof( DocumentPresentation.Width ) ] = paper.Width,
            [ nameof( DocumentPresentation.Height ) ] = paper.Height,
            [ nameof( DocumentPresentation.Top ) ] = paper.Top,
            [ nameof( DocumentPresentation.Bottom ) ] = paper.Bottom,
            [ nameof( DocumentPresentation.Left ) ] = paper.Left,
            [ nameof( DocumentPresentation.Right ) ] = paper.Right,
            [ ZoomField ] = zoom * DocumentViewState.PercentScale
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
        var ready = _fields.Values.All( v => v.Value is not null ) && Value( nameof( DocumentPresentation.Top ) ) <= Value( nameof( DocumentPresentation.Height ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Bottom ) ) <= Value( nameof( DocumentPresentation.Height ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Left ) ) <= Value( nameof( DocumentPresentation.Width ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Right ) ) <= Value( nameof( DocumentPresentation.Width ) ) * DocumentPresentation.MaximumMarginFraction;
        _apply.IsEnabled = ready;
        _error.Text = ready ? "" : UiText.EachMarginMustBeAtMost30OfIts;
    }
}
