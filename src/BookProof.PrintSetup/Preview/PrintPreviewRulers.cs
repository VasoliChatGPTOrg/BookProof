using System.Globalization;
using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.PrintSetup;

/// <summary>The length a ruler measures: where it begins on the ruler in pixels, how long it is, and the scale and the unit it is shown in.</summary>
public readonly record struct PrintRulerSpan( double Start, long Micrometers, double PixelsPerMicrometer, PaperUnit Unit );

/// <summary>
/// The rulers of the print preview (#418, #757): one above and one beside the viewport, which measure the page or the side the
/// view stands on from its top-left corner, in the unit of the profile. They follow the scale and the scrolling, and are only
/// shown: they change neither the print nor its settings.
/// </summary>
public sealed class PrintPreviewRulers : Grid
{
    private readonly Func<PrintPreviewUnit?> _measured;
    private readonly TextBlock _corner = Text( "", StudioClasses.Muted );
    private PaperUnit? _unit;

    internal PrintPreviewRulers( Control viewport, Func<PrintPreviewUnit?> measured )
    {
        _measured = measured;
        ColumnDefinitions = new( "Auto,*" );
        RowDefinitions = new( "Auto,*" );
        _corner.HorizontalAlignment = HorizontalAlignment.Center;
        _corner.VerticalAlignment = VerticalAlignment.Center;
        Place( _corner, 0, 0 );
        Place( Across, 0, 1 );
        Place( Down, 1, 0 );
        Place( viewport, 1, 1 );
        Across.IsVisible = Down.IsVisible = _corner.IsVisible = false;
        LayoutUpdated += ( _, _ ) => Measure();
        return;

        void Place( Control control, int row, int column )
        {
            SetRow( control, row );
            SetColumn( control, column );
            Children.Add( control );
        }
    }

    public PrintPreviewRuler Across { get; } = new( false );

    public PrintPreviewRuler Down { get; } = new( true );

    /// <summary>Shows the rulers in a unit; null hides them and gives their room to the pages.</summary>
    internal void Show( PaperUnit? unit )
    {
        if ( unit == _unit )
            return;
        _unit = unit;
        Across.IsVisible = Down.IsVisible = _corner.IsVisible = unit is not null;
        _corner.Text = unit is { } shown ? PaperUnits.Symbol( shown ) : "";
        Measure();
    }

    /// <summary>Takes the place and the scale of the page the view stands on, wherever scrolling, zooming or a new size put it.</summary>
    private void Measure()
    {
        if ( _unit is not { } unit )
            return;
        var page = _measured();
        Across.Span = Of( Across, page?.Width, point => point.X );
        Down.Span = Of( Down, page?.Height, point => point.Y );
        return;

        PrintRulerSpan? Of( PrintPreviewRuler ruler, double? length, Func<Point, double> along ) =>
            page is { PixelsPerMicrometer: > 0 } && length > 0 && page.TranslatePoint( default, ruler ) is { } corner
                ? new( along( corner ), ( long ) Math.Round( length.Value / page.PixelsPerMicrometer ), page.PixelsPerMicrometer, unit )
                : null;
    }
}

/// <summary>One ruler: marks along its edge at the pages, with numbers that are read from left to right or, beside the pages, upwards.</summary>
public sealed partial class PrintPreviewRuler : Control
{
    private readonly bool _down;

    [ StyledProperty ]
    public partial IBrush? Ink { get; set; }

    [ StyledProperty ]
    public partial IBrush? Edge { get; set; }

    static PrintPreviewRuler() => AffectsRender<PrintPreviewRuler>( InkProperty, EdgeProperty );

    internal PrintPreviewRuler( bool down )
    {
        _down = down;
        ClipToBounds = true;
        IsHitTestVisible = false;
        // A screen reader has the same measures in the fields of the page setup; the marks would only be noise.
        AutomationProperties.SetAccessibilityView( this, AccessibilityView.Raw );
    }

    /// <summary>What the ruler measures, or null while no page is shown.</summary>
    public PrintRulerSpan? Span
    {
        get;
        internal set
        {
            if ( field == value )
                return;
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>The marks that are in view, each with its distance from the beginning of the ruler.</summary>
    public IReadOnlyList<( PrintRulerMark Mark, double Along )> ShownMarks
    {
        get
        {
            if ( Span is not { } span )
                return [];
            var length = _down ? Bounds.Height : Bounds.Width;
            var from = Math.Max( 0, - span.Start / span.PixelsPerMicrometer );
            var to = Math.Min( span.Micrometers, ( length - span.Start ) / span.PixelsPerMicrometer );
            return to < from ? [] :
            [
                .. PrintRulerScale.Create( span.Unit, span.PixelsPerMicrometer )
                    .Marks( ( long ) from, ( long ) to )
                    .Select( mark => ( mark, span.Start + mark.Micrometers * span.PixelsPerMicrometer ) )
            ];
        }
    }

    public override void Render( DrawingContext context )
    {
        if ( Edge is not { } edge || Ink is not { } ink )
            return;

        Pen pen = new( edge );
        var depth = _down ? Bounds.Width : Bounds.Height;
        var size = StudioLayout.Number( "PrintRuler.NumberSize", this );
        var inset = StudioLayout.Number( "PrintRuler.NumberInset", this );
        context.DrawLine( pen, At( 0, depth ), At( _down ? Bounds.Height : Bounds.Width, depth ) );
        foreach ( var ( mark, along ) in ShownMarks )
        {
            context.DrawLine( pen, At( along, depth - Length( mark.Kind ) ), At( along, depth ) );
            if ( mark.Kind == PrintRulerMarkKind.Numbered )
            {
                DrawNumber( mark.Value, along );
            }
        }

        return;

        Point At( double along, double across ) => _down ? new( across, along ) : new( along, across );

        double Length( PrintRulerMarkKind kind ) => StudioLayout.Number( kind switch
        {
            PrintRulerMarkKind.Numbered => "PrintRuler.NumberedMark",
            PrintRulerMarkKind.Halfway => "PrintRuler.HalfwayMark",
            _ => "PrintRuler.Mark"
        }, this );

        void DrawNumber( decimal value, double along )
        {
            FormattedText number = new( value.ToString( "0.##", CultureInfo.CurrentCulture ), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Typeface.Default, size, ink );
            var turned = _down
                ? Matrix.CreateRotation( - Math.PI / 2 ) * Matrix.CreateTranslation( 0, along + inset + number.Width )
                : Matrix.CreateTranslation( along + inset, 0 );
            using ( context.PushTransform( turned ) )
            {
                context.DrawText( number, default );
            }
        }
    }
}
