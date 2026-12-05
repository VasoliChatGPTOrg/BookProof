using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Print;

/// <summary>
/// The print preview (#446): the units of one print as thumbnails and, beside them, the group the view stands in, at the
/// view's scale with its guides. It shows the artifacts it is given and holds only the view; the profile, the book and
/// the artifacts are never changed here. Page images are rendered on workers from the same PDFs an output writes and
/// kept in a bounded cache; an image that arrives for a print no longer shown is dropped.
/// </summary>
internal sealed class PrintPreviewPanel : Border, IDisposable
{
    private sealed record Thumbnail( int Unit );

    /// <summary>The way through a print without pages, which keeps a view's arrangement, surface, scale and guides until a print is shown.</summary>
    private static readonly PrintPreviewPlan NoPrint = PrintPreviewPlan.Create( 0,
        PrintImpositionPlan.Create( 0, 0, 0, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 0, 0, 0, 0, 0, false ) ),
        false );

    private readonly PrintPreviewOptions _options;
    private readonly PdfPageCache _images;
    private readonly ListBox _thumbnails;
    private readonly ScrollViewer _viewport;
    private readonly Grid _stage = new()
    {
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
    };

    private readonly TextBlock _status = StudioControls.Text( "", "muted" );
    private readonly TextBlock _problems = StudioControls.Text( "", "print-preview-problems" );
    private readonly TextBlock _message = StudioControls.Text( "", "muted" );
    private readonly List<Task> _loads = [];
    private PrintProfile? _profile;
    private ImmutableArray<byte> _bound;
    private int _generation;
    private bool _showing;
    private bool _disposed;

    internal PrintPreviewPanel( PrintPreviewOptions options )
    {
        _options = options;
        _images = new( options.Cache );
        Classes.Add( "studio-print-preview" );
        _thumbnails = new()
        {
            Classes = { "studio-print-preview-thumbnails" },
            // A recycled container is built once without its item.
            ItemTemplate = new FuncDataTemplate<Thumbnail?>( ( thumbnail, _ ) => thumbnail is null ? new StackPanel() : ThumbnailRow( thumbnail ) )
        };
        AutomationProperties.SetName( _thumbnails, UiText.PrintPreviewThumbnails );
        _thumbnails.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showing && _thumbnails.SelectedItem is Thumbnail thumbnail )
            {
                Change( ( view, plan ) => plan.Go( view, thumbnail.Unit ) );
            }
        };
        _viewport = new()
        {
            Classes = { "studio-print-preview-viewport" },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _stage
        };
        _viewport.SizeChanged += ( _, _ ) => ScaleStage();
        _message.TextWrapping = _problems.TextWrapping = TextWrapping.Wrap;
        _message.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        _message.TextAlignment = TextAlignment.Center;

        var footer = new StackPanel
        {
            Classes = { "studio-print-preview-status" },
            Children = { _status, _problems }
        };
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "PrintPreview.Columns" ),
            RowDefinitions = new( "*,Auto" )
        };
        Place( grid, _thumbnails, 0, 0 );
        Place( grid, _viewport, 0, 1 );
        Place( grid, _message, 0, 1 );
        Place( grid, footer, 1, 0 );
        Grid.SetColumnSpan( footer, 2 );
        Child = grid;
        ShowMessage( UiText.PrintPreviewPreparing );
    }

    /// <summary>What the preview shows and where it stands.</summary>
    internal PrintPreviewView View { get; private set; } = PrintPreviewView.Default;

    /// <summary>The units of the shown print and the way through them; null while no print is shown.</summary>
    internal PrintPreviewPlan? Plan { get; private set; }

    internal PrintArtifacts? Artifacts { get; private set; }

    /// <summary>Whether the shown print is older than the book or the profile, while a newer one is being made.</summary>
    internal bool Stale { get; private set; }

    internal string StatusText => _status.Text ?? "";

    internal string ProblemText => _problems.Text ?? "";

    /// <summary>The text shown instead of pages, or null while pages are shown.</summary>
    internal string? Message => _message.IsVisible ? _message.Text : null;

    internal int ThumbnailCount => _thumbnails.ItemCount;

    internal int SelectedThumbnail => _thumbnails.SelectedIndex;

    internal IReadOnlyList<PrintPreviewUnit> ShownUnits => [ .. _stage.Children.OfType<PrintPreviewUnit>() ];

    /// <summary>The percentage of actual size the stage is shown at.</summary>
    internal decimal ShownPercent { get; private set; } = PrintPreviewScale.ActualSizePercent;

    internal Size ViewportSize => _viewport.Bounds.Size;

    /// <summary>Completes once every image asked for so far has arrived or been dropped.</summary>
    internal Task ImagesTask => Task.WhenAll( _loads.ToArray() );

    /// <summary>The view changed: through a command, a thumbnail or a new print.</summary>
    internal event Action? ViewChanged;

    /// <summary>Shows a print. The view keeps its arrangement, surface, scale and guides, and its place where the new print still has it.</summary>
    internal void Show( PrintArtifacts artifacts, PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( artifacts );
        Artifacts = artifacts;
        _profile = profile;
        Stale = false;
        Plan = PrintPreviewPlan.Create( artifacts.PageCount, artifacts.Sheets, PrintMargins.BoundRight( profile ) );
        View = Plan.Normalize( View );
        ShowView( true );
    }

    /// <summary>Shows a text instead of pages: there is no print to show, or it could not be made.</summary>
    internal void ShowMessage( string text )
    {
        Artifacts = null;
        Plan = null;
        Stale = false;
        _generation ++;
        ClearStage();
        _showing = true;
        _thumbnails.ItemsSource = null;
        _showing = false;
        _status.Text = _problems.Text = "";
        _problems.IsVisible = false;
        ShowText( text );
        ViewChanged?.Invoke();
    }

    /// <summary>Marks the shown print as older than the book or profile; its pages stay until the newer print arrives.</summary>
    internal void ShowStale()
    {
        if ( Artifacts is null )
        {
            ShowText( UiText.PrintPreviewPreparing );
            return;
        }

        Stale = true;
        ShowStatus();
    }

    /// <summary>Changes the view. Without a print the arrangement, surface, scale and guides are kept for the next one.</summary>
    internal void Change( Func<PrintPreviewView, PrintPreviewPlan, PrintPreviewView> change )
    {
        ArgumentNullException.ThrowIfNull( change );
        var plan = Plan ?? NoPrint;
        var changed = plan.Normalize( change( View, plan ) );
        if ( changed == View )
            return;

        var relaid = changed.Surface != View.Surface;
        View = changed;
        if ( Plan is null )
        {
            ViewChanged?.Invoke();
            return;
        }

        ShowView( relaid );
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _generation ++;
        ClearStage();
        _images.Dispose();
    }

    private static void Place( Grid grid, Control control, int row, int column )
    {
        Grid.SetRow( control, row );
        Grid.SetColumn( control, column );
        grid.Children.Add( control );
    }

    private void ShowText( string text )
    {
        _message.Text = text;
        _message.IsVisible = true;
        _viewport.IsVisible = false;
    }

    /// <summary>Shows the view: the thumbnails of its surface, the group it stands in and the status.</summary>
    private void ShowView( bool surfaceChanged )
    {
        var ( artifacts, plan ) = ( Artifacts!, Plan! );
        var pdf = artifacts.Pdf( View.Surface );
        if ( pdf != _bound || surfaceChanged )
        {
            // Another PDF: every image asked for so far belongs to the one before it.
            _generation ++;
            _bound = pdf;
            if ( !pdf.IsDefaultOrEmpty )
            {
                _images.Bind( pdf );
            }

            _showing = true;
            _thumbnails.ItemsSource = pdf.IsDefaultOrEmpty ? null : Enumerable.Range( 0, plan.UnitCount( View.Surface ) ).Select( unit => new Thumbnail( unit ) ).ToArray();
            _showing = false;
        }

        ClearStage();
        if ( pdf.IsDefaultOrEmpty || plan.UnitCount( View.Surface ) == 0 )
        {
            ShowText( View.Surface == PrintPreviewSurface.Sheets && !artifacts.Sheets.Problems.IsEmpty ? SheetProblems( artifacts.Sheets ) : UiText.PrintPreviewNoPages );
        }
        else
        {
            _message.IsVisible = false;
            _viewport.IsVisible = true;
            FillStage( artifacts, plan );
            _showing = true;
            _thumbnails.SelectedIndex = View.Unit;
            _thumbnails.ScrollIntoView( View.Unit );
            _showing = false;
        }

        ShowStatus();
        ViewChanged?.Invoke();
    }

    private void ClearStage()
    {
        foreach ( var unit in _stage.Children.OfType<PrintPreviewUnit>() )
        {
            unit.Image = null;
        }

        _stage.Children.Clear();
        _stage.ColumnDefinitions.Clear();
        _stage.RowDefinitions.Clear();
        _loads.RemoveAll( load => load.IsCompleted );
    }

    /// <summary>Places the units of the group the view stands in: beside each other, or as the rows of a grid.</summary>
    private void FillStage( PrintArtifacts artifacts, PrintPreviewPlan plan )
    {
        var spread = plan.Spreads( View.Arrangement, View.Surface )[ plan.SpreadIndex( View ) ];
        var columns = Columns( spread.Units.Length );
        for ( var column = 0; column < columns; column ++ )
        {
            _stage.ColumnDefinitions.Add( new( GridLength.Auto ) );
        }

        for ( var row = 0; row < ( spread.Units.Length + columns - 1 ) / columns; row ++ )
        {
            _stage.RowDefinitions.Add( new( GridLength.Auto ) );
        }

        _stage.ColumnSpacing = _stage.RowSpacing = View.Arrangement == PrintPreviewArrangement.Multiple ? StudioLayout.Number( "PrintPreview.UnitGap" ) : 0;
        for ( var place = 0; place < spread.Units.Length; place ++ )
        {
            if ( spread.Units[ place ] is not { } unit )
                continue;

            var shown = new PrintPreviewUnit( unit, Guides( artifacts, unit ), View.Guides );
            AutomationProperties.SetName( shown, UnitName( artifacts, unit ) );
            shown.PointerPressed += ( _, _ ) => Change( ( view, way ) => way.Go( view, unit ) );
            Place( _stage, shown, place / columns, place % columns );
            _loads.Add( LoadAsync( unit, bitmap => shown.Image = bitmap ) );
        }

        ScaleStage();
    }

    private int Columns( int units ) => View.Arrangement == PrintPreviewArrangement.Multiple ? Math.Min( units, PrintPreviewPlan.MultipleColumns ) : units;

    /// <summary>Gives every shown unit its size at the view's scale; a fitted group is measured against the viewport as it is now.</summary>
    private void ScaleStage()
    {
        if ( Artifacts is not { } artifacts || _stage.ColumnDefinitions.Count == 0 )
            return;

        var unit = artifacts.UnitSize( View.Surface );
        var ( columns, rows ) = ( _stage.ColumnDefinitions.Count, _stage.RowDefinitions.Count );
        var inset = 2 * StudioLayout.Number( "PrintPreview.FitInset" );
        ShownPercent = PrintPreviewScale.Percent( View,
            unit.Width * columns,
            unit.Height * rows,
            _viewport.Bounds.Width - inset - _stage.ColumnSpacing * ( columns - 1 ),
            _viewport.Bounds.Height - inset - _stage.RowSpacing * ( rows - 1 ),
            _options.DisplayCalibration );
        var pixelsPerPoint = PrintPreviewScale.PixelsPerPointAt( ShownPercent, _options.DisplayCalibration );
        foreach ( var shown in _stage.Children.OfType<PrintPreviewUnit>() )
        {
            shown.Scale( unit, pixelsPerPoint );
        }

        ShowStatus();
    }

    private ImmutableArray<PrintGuide> Guides( PrintArtifacts artifacts, int unit )
    {
        if ( View.Surface == PrintPreviewSurface.Pages )
        {
            var page = PrintPreviewGuides.ForPage( _profile!, unit, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers );
            return [ new( PrintGuideKind.Bleed, page.Bleed ), new( PrintGuideKind.Text, page.Text ), new( PrintGuideKind.Trim, page.Trim ) ];
        }

        var side = PrintPreviewGuides.ForSide( artifacts.Sheets, unit, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers );
        return
        [
            new( PrintGuideKind.Printable, side.Printable ),
            .. side.Pages.Select( page => new PrintGuide( PrintGuideKind.Bleed, page.Bleed ) ),
            .. side.Pages.Select( page => new PrintGuide( PrintGuideKind.Trim, page.Trim ) )
        ];
    }

    private IEnumerable<PrintGuideProblem> GuideProblems( PrintArtifacts artifacts, int unit ) => View.Surface == PrintPreviewSurface.Pages
        ? PrintPreviewGuides.ForPage( _profile!, unit, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers ).Problems
        : PrintPreviewGuides.ForSide( artifacts.Sheets, unit, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers ).Problems;

    private string UnitName( PrintArtifacts artifacts, int unit )
    {
        if ( View.Surface == PrintPreviewSurface.Pages )
            return UiText.Format( UiText.PrintPreviewPageOf, unit + 1, artifacts.PageCount );
        var side = artifacts.Sheets.Sides[ unit ];
        return UiText.Format( UiText.PrintPreviewSideOf, side.Sheet + 1, artifacts.Sheets.SheetCount, side.Back ? UiText.PrintPreviewBack : UiText.PrintPreviewFront );
    }

    private static string SheetProblems( PrintImpositionPlan sheets ) => string.Join( " ", sheets.Problems.Select( problem => problem switch
    {
        PrintImpositionProblem.FoldedSheetsNeedBothSides => UiText.PrintPreviewFoldedNeedBothSides,
        _ => UiText.PrintPreviewPagesDoNotFitSheet
    } ) );

    /// <summary>Says where the view stands and at what scale, and names what cannot be printed as stated; nothing is hidden or clamped.</summary>
    private void ShowStatus()
    {
        if ( Artifacts is not { } artifacts || Plan is not { } plan || plan.UnitCount( View.Surface ) == 0 || artifacts.Pdf( View.Surface ).IsDefaultOrEmpty )
        {
            _status.Text = Stale ? UiText.PrintPreviewUpdating : "";
            _problems.Text = "";
            _problems.IsVisible = false;
            return;
        }

        var place = UnitName( artifacts, View.Unit );
        var scale = UiText.Format( UiText.PrintPreviewScale, ShownPercent );
        _status.Text = string.Join( " · ", new[] { place, scale, Stale ? UiText.PrintPreviewUpdating : null }.OfType<string>() );

        List<string> problems = [];
        foreach ( var problem in ShownUnits.SelectMany( unit => GuideProblems( artifacts, unit.Unit ) ).Distinct() )
        {
            problems.Add( problem switch
            {
                PrintGuideProblem.TextAreaIsEmpty => UiText.PrintPreviewNoTextArea,
                PrintGuideProblem.PrintableAreaIsEmpty => UiText.PrintPreviewNoPrintableArea,
                _ => UiText.PrintPreviewPageOutsidePrintable
            } );
        }

        if ( View.Surface == PrintPreviewSurface.Pages && !artifacts.Sheets.Problems.IsEmpty )
        {
            problems.Add( SheetProblems( artifacts.Sheets ) );
        }

        if ( View.Guides && View.Surface == PrintPreviewSurface.Pages && PrintPreviewGuides.ForPage( _profile!, View.Page, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers ).BookMarginsMayDiffer )
        {
            problems.Add( UiText.PrintPreviewBookMargins );
        }

        if ( View.Zoom == PrintPreviewZoom.ActualSize )
        {
            problems.Add( UiText.PrintPreviewActualSizeNote );
        }

        if ( !artifacts.Findings.IsEmpty )
        {
            problems.Add( UiText.Format( UiText.PrintPreviewFindings, artifacts.Findings.Length ) );
        }

        _problems.Text = string.Join( " ", problems );
        _problems.IsVisible = problems.Count > 0;
        ToolTip.SetTip( _problems, artifacts.Findings.IsEmpty ? null : string.Join( Environment.NewLine, artifacts.Findings ) );
    }

    private StackPanel ThumbnailRow( Thumbnail thumbnail )
    {
        var image = new Image
        {
            Classes = { "studio-print-preview-thumbnail" }
        };
        var row = new StackPanel
        {
            Children =
            {
                image, StudioControls.Text( ( thumbnail.Unit + 1 ).ToString( System.Globalization.CultureInfo.CurrentCulture ), "muted" )
            }
        };
        var attached = false;

        void ShowThumbnail( Bitmap bitmap )
        {
            if ( !attached )
            {
                bitmap.Dispose();
                return;
            }

            ( image.Source as IDisposable )?.Dispose();
            image.Source = bitmap;
        }

        row.AttachedToVisualTree += ( _, _ ) =>
        {
            attached = true;
            _loads.Add( LoadAsync( thumbnail.Unit, ShowThumbnail ) );
        };
        row.DetachedFromVisualTree += ( _, _ ) =>
        {
            attached = false;
            ( image.Source as IDisposable )?.Dispose();
            image.Source = null;
        };
        return row;
    }

    /// <summary>Renders one unit of the bound PDF on a worker and hands its image over, unless another print is shown by then.</summary>
    private async Task LoadAsync( int unit, Action<Bitmap> show )
    {
        var generation = _generation;
        try
        {
            var png = await _images.GetAsync( unit + 1 );
            var bitmap = await Task.Run( () => PdfDisplayBitmap.Create( png, false ) );
            if ( generation != _generation || _disposed )
            {
                bitmap.Dispose();
                return;
            }

            show( bitmap );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException or ObjectDisposedException )
        {
            // The image of one unit could not be made; the unit stays empty with its guides and its place in the status.
        }
    }
}
