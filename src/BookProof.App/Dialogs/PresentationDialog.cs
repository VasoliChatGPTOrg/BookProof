using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

internal sealed class UniformComparisonDialog : StudioDialog
{
    internal UniformComparisonDialog( UniformComparison current )
    {
        Classes.Add( StudioClasses.PresentationDialog );
        Title = UiText.UniformTypographySettings;
        var font = ChoiceField( "UniformComparisonFont",
            [
                new( ReadingFont.Serif, UiText.SerifFontFamily ),
                new( ReadingFont.SansSerif, UiText.SansFontFamily ),
                new( ReadingFont.Monospace, UiText.MonospaceFontFamily )
            ],
            current.Font,
            UiText.ReadingFont );
        var size = Number( "UniformComparisonSize", UiText.UniformTypographyPointSize, current.PointSize,
            UniformComparison.MinimumPointSize, UniformComparison.MaximumPointSize );
        var width = Number( "UniformComparisonWidth", UiText.UniformTypographyColumnWidth, current.ColumnWidth,
            UniformComparison.MinimumColumnWidth, UniformComparison.MaximumColumnWidth );
        var apply = Register( "UniformComparisonApply",
            PrimaryButton( UiText.ApplyView,
                () => current with
                {
                    Font = ( ( DialogOption<ReadingFont> ) font.SelectedItem! ).Value,
                    PointSize = ( int ) ( size.Value ?? current.PointSize ),
                    ColumnWidth = ( int ) ( width.Value ?? current.ColumnWidth )
                } ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.UniformTypographyHelp ) ],
            apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( UiText.ReadingFont ), font,
                    Pair( UiText.UniformTypographyPointSize, size, UiText.UniformTypographyColumnWidth, width )
                }
            } );
    }

    private NumericUpDown Number( string name, string label, int value, int minimum, int maximum ) => Register( name, new NumericUpDown
    {
        Value = value,
        Minimum = minimum,
        Maximum = maximum,
        Increment = 1
    }, label );
}

internal sealed class PresentationDialog : StudioDialog
{
    private const string ZoomField = "Zoom";

    private readonly Dictionary<string, NumericUpDown> _fields = [];
    private readonly CheckBox _fit;
    private readonly ComboBox _typography;
    private readonly ComboBox _font;
    private readonly TextBlock _error;
    private readonly Button _apply;

    internal PresentationDialog( DocumentPresentation paper, double zoom )
    {
        Classes.Add( StudioClasses.PresentationDialog );
        Title = UiText.DocumentViewPreferences2;
        CanResize = true;
        var form = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        form.Children.Add( DialogTitle( UiText.DocumentViewPreferences2, large: true ) );
        form.Children.Add( WrappedText( UiText.ActiveBookSourceOnlyViewPixelsControlReadingGeometry ) );
        _typography = Register( "PresentationTypography", StudioControls.Choice( UiText.ProofingTypography,
            new ViewChoice<DocumentTypography>( DocumentTypography.Book, UiText.BookTypography ),
            new ViewChoice<DocumentTypography>( DocumentTypography.Proofing, UiText.NeutralProofingTypography ) ) );
        _font = Register( "PresentationFont",
            StudioControls.Choice( UiText.ReadingFont,
                new ViewChoice<ReadingFont>( ReadingFont.Book, UiText.BookFont ),
                new ViewChoice<ReadingFont>( ReadingFont.Serif, UiText.SerifFontFamily ),
                new ViewChoice<ReadingFont>( ReadingFont.SansSerif, UiText.SansFontFamily ),
                new ViewChoice<ReadingFont>( ReadingFont.Monospace, UiText.MonospaceFontFamily ) ) );
        form.Children.Add( Pair( UiText.ProofingTypography, _typography, UiText.ReadingFont, _font ) );
        form.Children.Add( Pair( UiText.PaperWidth,
            Number( nameof( DocumentPresentation.Width ), UiText.PaperWidth, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumWidth ),
            UiText.PaperHeight,
            Number( nameof( DocumentPresentation.Height ), UiText.PaperHeight, DocumentPresentation.MinimumDimension, DocumentPresentation.MaximumHeight ) ) );
        form.Children.Add( Pair( UiText.TopMargin,
            Number( nameof( DocumentPresentation.Top ), UiText.TopMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ),
            UiText.BottomMargin,
            Number( nameof( DocumentPresentation.Bottom ), UiText.BottomMargin, 0, ( decimal ) ( DocumentPresentation.MaximumHeight * DocumentPresentation.MaximumMarginFraction ) ) ) );
        form.Children.Add( Pair( FormattingText.LeftMargin,
            Number( nameof( DocumentPresentation.Left ), FormattingText.LeftMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ),
            FormattingText.RightMargin,
            Number( nameof( DocumentPresentation.Right ), FormattingText.RightMargin, 0, ( decimal ) ( DocumentPresentation.MaximumWidth * DocumentPresentation.MaximumMarginFraction ) ) ) );
        form.Children.Add( Pair( UiText.ReadingZoomPercent,
            Number( ZoomField, UiText.ReadingZoomPercent, ( decimal ) DocumentViewState.MinimumZoom * DocumentViewState.PercentScale, ( decimal ) DocumentViewState.MaximumZoom * DocumentViewState.PercentScale ),
            UiText.Units,
            new TextBlock
            {
                Text = UiText.ViewPixels
            } ) );
        _fit = Register( "PresentationFit", new CheckBox
        {
            Content = UiText.ReflowPaperToPaneWidth
        } );
        form.Children.Add( _fit );
        form.Children.Add( WrappedText( UiText.ReflowWrapsTextWithinThePaneFixedPaperWidth ) );
        _error = Register( "PresentationError", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        } );
        form.Children.Add( _error );
        _apply = Register( "PresentationApply", new Button
        {
            Content = UiText.ApplyView,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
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
            Classes = { StudioClasses.DialogContent }
        };
        root.Children.Add( new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        } );
        Place( root, Row( reset, cancel, _apply ), 1 );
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
        _error.Text = ready ? "" : UiText.EachMarginMustBeAtMost30OfIts;
    }
}
