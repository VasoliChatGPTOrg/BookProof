using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed class UniformComparisonDialog : DialogView
{
    public UniformComparisonDialog( UniformComparison current )
    {
        CanResize = true;
        Classes.Add( StudioClasses.PresentationDialog );
        Title = DocumentSurfacesText.UniformTypographySettings;
        var font = Forms.ChoiceField( "UniformComparisonFont",
            [
                new( ReadingFont.Serif, DocumentSurfacesText.SerifFontFamily ),
                new( ReadingFont.SansSerif, DocumentSurfacesText.SansFontFamily ),
                new( ReadingFont.Monospace, DocumentSurfacesText.MonospaceFontFamily )
            ],
            current.Font,
            DocumentSurfacesText.ReadingFont );
        var size = Number( "UniformComparisonSize", DocumentSurfacesText.UniformTypographyPointSize, current.PointSize,
            UniformComparison.MinimumPointSize, UniformComparison.MaximumPointSize );
        var width = Number( "UniformComparisonWidth", DocumentSurfacesText.UniformTypographyColumnWidth, current.ColumnWidth,
            UniformComparison.MinimumColumnWidth, UniformComparison.MaximumColumnWidth );
        var apply = Forms.Register( "UniformComparisonApply",
            Forms.PrimaryButton( DocumentSurfacesText.ApplyView,
                () => current with
                {
                    Font = ( ( DialogOption<ReadingFont> ) font.SelectedItem! ).Value,
                    PointSize = ( int ) ( size.Value ?? current.PointSize ),
                    ColumnWidth = ( int ) ( width.Value ?? current.ColumnWidth )
                } ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( DocumentSurfacesText.UniformTypographyHelp ) ],
            apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( DocumentSurfacesText.ReadingFont ), font,
                    Pair( DocumentSurfacesText.UniformTypographyPointSize, size, DocumentSurfacesText.UniformTypographyColumnWidth, width )
                }
            } );
    }

    private NumericUpDown Number( string name, string label, int value, int minimum, int maximum ) => Forms.Register( name, new NumericUpDown
    {
        Value = value,
        Minimum = minimum,
        Maximum = maximum,
        Increment = 1
    }, label );
}

public sealed class PresentationDialog : DialogView
{
    private const string ZoomField = "Zoom";

    private readonly Dictionary<string, NumericUpDown> _fields = [];
    private readonly CheckBox _fit;
    private readonly ComboBox _typography;
    private readonly ComboBox _font;
    private readonly TextBlock _error;
    private readonly Button _apply;

    public PresentationDialog( DocumentPresentation paper, double zoom )
    {
        CanResize = true;
        Classes.Add( StudioClasses.PresentationDialog );
        Title = DocumentSurfacesText.DocumentViewPreferences2;
        var form = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        form.Children.Add( DialogTitle( DocumentSurfacesText.DocumentViewPreferences2, large: true ) );
        form.Children.Add( WrappedText( DocumentSurfacesText.ActiveBookSourceOnlyViewPixelsControlReadingGeometry ) );
        _typography = Forms.Register( "PresentationTypography", StudioControls.Choice( DocumentSurfacesText.ProofingTypography,
            new ViewChoice<DocumentTypography>( DocumentTypography.Book, DocumentSurfacesText.BookTypography ),
            new ViewChoice<DocumentTypography>( DocumentTypography.Proofing, DocumentSurfacesText.NeutralProofingTypography ) ) );
        _font = Forms.Register( "PresentationFont",
            StudioControls.Choice( DocumentSurfacesText.ReadingFont,
                new ViewChoice<ReadingFont>( ReadingFont.Book, DocumentSurfacesText.BookFont ),
                new ViewChoice<ReadingFont>( ReadingFont.Serif, DocumentSurfacesText.SerifFontFamily ),
                new ViewChoice<ReadingFont>( ReadingFont.SansSerif, DocumentSurfacesText.SansFontFamily ),
                new ViewChoice<ReadingFont>( ReadingFont.Monospace, DocumentSurfacesText.MonospaceFontFamily ) ) );
        form.Children.Add( Pair( DocumentSurfacesText.ProofingTypography, _typography, DocumentSurfacesText.ReadingFont, _font ) );
        form.Children.Add( Pair( DocumentSurfacesText.PaperWidth,
            Number( nameof( DocumentPresentation.Width ), DocumentSurfacesText.PaperWidth, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumWidth ),
            DocumentSurfacesText.PaperHeight,
            Number( nameof( DocumentPresentation.Height ), DocumentSurfacesText.PaperHeight, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumHeight ) ) );
        form.Children.Add( Pair( DocumentSurfacesText.TopMargin,
            Number( nameof( DocumentPresentation.Top ), DocumentSurfacesText.TopMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ),
            DocumentSurfacesText.BottomMargin,
            Number( nameof( DocumentPresentation.Bottom ), DocumentSurfacesText.BottomMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ) ) );
        form.Children.Add( Pair( ControlsText.LeftMargin,
            Number( nameof( DocumentPresentation.Left ), ControlsText.LeftMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ),
            ControlsText.RightMargin,
            Number( nameof( DocumentPresentation.Right ), ControlsText.RightMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ) ) );
        form.Children.Add( Pair( DocumentSurfacesText.ReadingZoomPercent,
            Number( ZoomField, DocumentSurfacesText.ReadingZoomPercent, ( decimal ) DocumentViewState.MinimumZoom * DocumentViewState.PercentScale, ( decimal ) DocumentViewState.MaximumZoom * DocumentViewState.PercentScale ),
            DocumentSurfacesText.Units,
            new TextBlock
            {
                Text = DocumentSurfacesText.ViewPixels
            } ) );
        _fit = Forms.Register( "PresentationFit", new CheckBox
        {
            Content = DocumentSurfacesText.ReflowPaperToPaneWidth
        } );
        form.Children.Add( _fit );
        form.Children.Add( WrappedText( DocumentSurfacesText.ReflowWrapsTextWithinThePaneFixedPaperWidth ) );
        _error = Forms.Register( "PresentationError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( _error );
        _apply = Forms.Register( "PresentationApply", new Button
        {
            Content = DocumentSurfacesText.ApplyView,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        } );
        var reset = Forms.Register( "PresentationReset", new Button
        {
            Content = DocumentSurfacesText.ResetPaperAndZoom
        } );
        var cancel = Forms.CancelButton();
        reset.Click += ( _, _ ) => Load( new(), DocumentViewState.DefaultZoom );
        _apply.Click += ( _, _ ) => Close( Choice() );
        var root = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Classes = { StudioClasses.DialogContent }
        };
        root.Children.Add( new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        } );
        Place( root, WrappingRow( reset, cancel, _apply ), 1 );
        Content = root;
        foreach ( var field in _fields.Values )
        {
            field.ValueChanged += ( _, _ ) => Validate();
        }

        Load( paper, zoom );
    }

    private NumericUpDown Number( string name, string label, decimal min, decimal max )
    {
        var field = Forms.Register( "Presentation" + name, new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Increment = 1,
            ShowButtonSpinner = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        AutomationProperties.SetName( field, ControlsText.Format( DocumentSurfacesText.ViewPreference, label ) );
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
        FitToPane = _fit.IsChecked == true,
        Typography = ( ( ViewChoice<DocumentTypography> ) _typography.SelectedItem! ).Value,
        Font = ( ( ViewChoice<ReadingFont> ) _font.SelectedItem! ).Value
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
        _typography.SelectedItem = _typography.Items.OfType<ViewChoice<DocumentTypography>>().Single( choice => choice.Value == paper.Typography );
        _font.SelectedItem = _font.Items.OfType<ViewChoice<ReadingFont>>().Single( choice => choice.Value == paper.Font );
        Validate();
    }

    private void Validate()
    {
        var ready = _fields.Values.All( v => v.Value is not null ) && Value( nameof( DocumentPresentation.Top ) ) <= Value( nameof( DocumentPresentation.Height ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Bottom ) ) <= Value( nameof( DocumentPresentation.Height ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Left ) ) <= Value( nameof( DocumentPresentation.Width ) ) * DocumentPresentation.MaximumMarginFraction && Value( nameof( DocumentPresentation.Right ) ) <= Value( nameof( DocumentPresentation.Width ) ) * DocumentPresentation.MaximumMarginFraction;
        _apply.IsEnabled = ready;
        _error.Text = ready ? "" : DocumentSurfacesText.EachMarginMustBeAtMost30OfIts;
    }
}
