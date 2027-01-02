using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The print preview (#446): the units of one print as thumbnails and, beside them, the group the view stands in, at the
/// view's scale with its guides. Comparing (#591), the same group of the print it is compared with stands before it, at
/// the same scale, and a frame marks the units that differ, there and among the thumbnails (#688). Below them it lists, where
/// the view asks for it, what preparing the print changed in the book (#427); a change selected there leads to its page. Where the
/// output writes only named pages (#418), the thumbnails of the others are dimmed and say so. It
/// shows the artifacts it is given and holds only the view; the profile, the book and the artifacts are never changed here. Page images are
/// rendered on workers from the same PDFs an output writes, again at a sharper resolution once the view is zoomed beyond
/// the preview's own, and kept in bounded caches; an image that arrives for a print, a group or a resolution no longer
/// shown is dropped.
/// </summary>
public sealed class PrintPreviewPanel : Border, IDisposable
{
    private sealed record Thumbnail( int Unit, string Name, bool Differs, bool Written );

    /// <summary>
    /// The units of one print in the group the stage shows, with the print they come from and the resolution of their
    /// images. A newer generation asks for the images again; an image asked for by an older one is dropped.
    /// </summary>
    private sealed class StageHalf( PrintArtifacts artifacts, PrintProfile profile, PrintPreviewImages images, Grid units, TextBlock? caption, bool before ) : IDisposable
    {
        internal PrintArtifacts Artifacts => artifacts;

        internal PrintProfile Profile => profile;

        internal PrintPreviewImages Images => images;

        internal Grid Units => units;

        internal TextBlock? Caption => caption;

        internal bool Before => before;

        internal int Dpi { get; set; }

        internal LatestOperation Loading { get; } = new();

        public void Dispose()
        {
            Loading.Dispose();
            foreach ( var unit in Shown )
            {
                unit.Image = null;
            }
        }

        internal IEnumerable<PrintPreviewUnit> Shown => units.Children.OfType<PrintPreviewUnit>();
    }

    /// <summary>The way through a print without pages, which keeps a view's arrangement, surface, scale and guides until a print is shown.</summary>
    private static readonly PrintPreviewPlan NoPrint = PrintPreviewPlan.Create( 0,
        PrintImpositionPlan.Create( 0, 0, 0, new( PrintImpositionKind.Sequential, 0, PrintSheetDuplex.Off, 0, 0, 0, 0, 0, false ) ) );

    private readonly PrintPreviewOptions _options;
    private readonly PrintPreviewImages _images, _beforeImages;
    private readonly List<StageHalf> _halves = [];
    private readonly ListBox _thumbnails;
    private readonly ScrollViewer _viewport;
    private readonly Grid _stage = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly TextBlock _status = Text( "", StudioClasses.Muted );
    private readonly TextBlock _sheets = Text( "", StudioClasses.Muted );
    private readonly TextBlock _problems = Text( "", StudioClasses.PrintPreviewProblems );
    private readonly TextBlock _message = Announced( Text( "", StudioClasses.Muted ) );
    private readonly TextBlock _changesHeading = Text( "", StudioClasses.Strong );
    private readonly DockPanel _changesSection;
    private readonly List<Task> _loads = [];
    private PrintProfile? _profile;
    private int _generation;
    private bool _showing;
    private bool _disposed;

    public PrintPreviewPanel( PrintPreviewOptions options )
    {
        _options = options;
        _images = new( options );
        _beforeImages = new( options );
        Classes.Add( StudioClasses.PrintPreview );
        _thumbnails = new()
        {
            // A recycled container is built once without its item.
            ItemTemplate = new FuncDataTemplate<Thumbnail?>( ( thumbnail, _ ) => thumbnail is null ? new StackPanel() : ThumbnailRow( thumbnail ) )
        };
        _thumbnails.ContainerPrepared += ( _, prepared ) =>
        {
            if ( _thumbnails.Items[ prepared.Index ] is not Thumbnail thumbnail )
                return;
            AutomationProperties.SetName( prepared.Container, thumbnail.Name );
            ToolTip.SetTip( prepared.Container, thumbnail.Name );
        };
        AutomationProperties.SetName( _thumbnails, PrintSetupText.PrintPreviewThumbnails );
        _thumbnails.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showing && _thumbnails.SelectedItem is Thumbnail thumbnail )
            {
                Change( ( view, plan ) => plan.Go( view, thumbnail.Unit ) );
            }
        };
        _viewport = new()
        {
            Classes = { StudioClasses.PrintPreviewViewport },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _stage
        };
        _viewport.SizeChanged += ( _, _ ) =>
        {
            var previous = ShownPercent;
            ScaleStage();
            if ( ShownPercent != previous )
            {
                ViewChanged?.Invoke();
            }
        };
        // The wheel with Control zooms by the stated steps; without it, the viewport scrolls.
        _viewport.AddHandler( PointerWheelChangedEvent, ZoomByWheel, RoutingStrategies.Tunnel );
        _message.TextWrapping = _problems.TextWrapping = _sheets.TextWrapping = TextWrapping.Wrap;
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        _message.TextAlignment = TextAlignment.Center;

        var footer = new StackPanel
        {
            Classes = { StudioClasses.PrintPreviewStatus },
            Children = { _status, _sheets, _problems }
        };
        _changesSection = ChangesSection();
        SizeChanged += ( _, size ) => _changesSection.MaxHeight = size.NewSize.Height * StudioLayout.Number( "PrintChanges.Share" );
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "PrintPreview.Columns" ),
            RowDefinitions = new( "*,Auto,Auto" )
        };
        Place( grid, _thumbnails, 0, 0 );
        Rulers = new( _viewport, () => _viewport.IsVisible ? ShownUnits.FirstOrDefault( shown => shown.Unit == View.Unit ) : null );
        Place( grid, Rulers, 0, 1 );
        Place( grid, _message, 0, 1 );
        Place( grid, _changesSection, 1, 0 );
        Place( grid, footer, 2, 0 );
        Grid.SetColumnSpan( _changesSection, 2 );
        Grid.SetColumnSpan( footer, 2 );
        Child = grid;
        ShowMessage( PrintSetupText.PrintPreviewPreparing );
    }

    /// <summary>What the preview shows and where it stands.</summary>
    public PrintPreviewView View { get; private set; } = PrintPreviewView.Default;

    /// <summary>The units of the shown print and the way through them; null while no print is shown.</summary>
    public PrintPreviewPlan? Plan { get; private set; }

    public PrintArtifacts? Artifacts { get; private set; }

    /// <summary>The print the shown print is compared with, while the view compares and that print is laid out (#591).</summary>
    public PrintComparisonPrint? Before { get; private set; }

    /// <summary>Why the view compares but no print stands before the shown one, or null.</summary>
    public string? BeforeNote { get; private set; }

    /// <summary>Whether the stage shows the print it is compared with before the shown print.</summary>
    public bool Comparing => View.Compare && Before is not null && Artifacts is not null;

    internal bool PartialPreview { get; private set; }

    /// <summary>Whether the shown pages are provisional or belong to an earlier revision or profile.</summary>
    public bool Stale { get; private set; }

    public string StatusText => _status.Text ?? "";

    /// <summary>What the shown sheets add to the pages or change about them (#419): their scale, blank positions and a short last signature.</summary>
    public string SheetText => _sheets.Text ?? "";

    public string ProblemText => _problems.Text ?? "";

    /// <summary>The text shown instead of pages, or null while pages are shown.</summary>
    public string? Message => _message.IsVisible ? _message.Text : null;

    public int ThumbnailCount => _thumbnails.ItemCount;

    public int SelectedThumbnail => _thumbnails.SelectedIndex;

    public IReadOnlyList<PrintPreviewUnit> ShownUnits => [ .. _halves.Where( half => !half.Before ).SelectMany( half => half.Shown ) ];

    /// <summary>The units of the print compared with, in the places of the shown units; a place that print has no unit for is an empty unit without guides.</summary>
    public IReadOnlyList<PrintPreviewUnit> ShownBeforeUnits => [ .. _halves.Where( half => half.Before ).SelectMany( half => half.Shown ) ];

    /// <summary>The captions over the two prints while comparing: before, then after.</summary>
    public IReadOnlyList<string> Captions => [ .. _halves.Select( half => half.Caption?.Text ).OfType<string>() ];

    /// <summary>What preparing the shown print changed in the book, listed below its units while the view asks for it (#427).</summary>
    public PrintChangesTable Changes { get; } = new();

    /// <summary>The rulers beside the shown units, which the reader turns on and off (#757).</summary>
    public PrintPreviewRulers Rulers { get; }

    /// <summary>The pages the profile has the output write (#418).</summary>
    public PrintOutputRange Range { get; private set; } = PrintOutputRange.Everything;

    /// <summary>What the list of changes is headed with, or null while it is not shown.</summary>
    public string? ChangesHeading => _changesSection.IsVisible ? _changesHeading.Text : null;

    /// <summary>The resolution the images of the shown units are rendered at for the view's scale.</summary>
    public int StageDpi => _halves.FirstOrDefault( half => !half.Before )?.Dpi ?? _options.PreviewDpi;

    /// <summary>The percentage of actual size the stage is shown at.</summary>
    public decimal ShownPercent { get; private set; } = PrintPreviewScale.ActualSizePercent;

    public Size ViewportSize => _viewport.Bounds.Size;

    /// <summary>Completes once every image asked for so far has arrived or been dropped.</summary>
    public Task ImagesTask => Task.WhenAll( _loads.ToArray() );

    /// <summary>The view changed: through a command, a thumbnail or a new print.</summary>
    public event Action? ViewChanged;

    internal event Action<PrintPosition?>? PageRequested;

    /// <summary>The reader asked for the source of a change that is listed below the units.</summary>
    internal event Action<PrintPreparationChange>? SourceRequested;

    /// <summary>
    /// Shows a print, and the print it is compared with or why there is none. The view keeps its arrangement, surface,
    /// scale, guides and comparison, and its place where the new print still has it.
    /// </summary>
    public void Show( PrintArtifacts artifacts, PrintProfile profile, PrintComparisonPrint? before = null, string? beforeNote = null, bool partialPreview = false, PrintPosition? position = null )
    {
        ArgumentNullException.ThrowIfNull( artifacts );
        Artifacts = artifacts;
        _profile = profile;
        Before = before;
        BeforeNote = before is null ? beforeNote : null;
        Stale = PartialPreview = partialPreview;
        Plan = PrintPreviewPlan.Create( artifacts.PageCount, artifacts.Sheets );
        View = artifacts.PageFor( position ) is { } page ? Plan.GoToPage( View, page ) : Plan.Normalize( View );
        ShowView( true );
    }

    /// <summary>Shows a text instead of pages: there is no print to show, or it could not be made.</summary>
    public void ShowMessage( string text )
    {
        Artifacts = null;
        Before = null;
        BeforeNote = null;
        Plan = null;
        Stale = PartialPreview = false;
        _generation ++;
        ClearStage();
        _showing = true;
        _thumbnails.ItemsSource = null;
        _showing = false;
        ShowChanges();
        _status.Text = "";
        Say( _sheets, [] );
        Say( _problems, [] );
        ShowText( text );
        ViewChanged?.Invoke();
    }

    /// <summary>Marks what the output writes of the shown print, which stays as it is.</summary>
    public void ShowRange( PrintOutputRange range )
    {
        if ( range == Range )
            return;
        Range = range;
        if ( Artifacts is not { } artifacts || !_viewport.IsVisible )
            return;
        ListThumbnails( artifacts, Plan! );
        SelectThumbnail();
        ShowStatus();
        ViewChanged?.Invoke();
    }

    /// <summary>Marks the shown print as older than the book or profile; its pages stay until the newer print arrives.</summary>
    public void ShowStale()
    {
        if ( Artifacts is null )
        {
            ShowText( PrintSetupText.PrintPreviewPreparing );
            return;
        }

        Stale = true;
        ShowStatus();
    }

    /// <summary>Changes the view. Without a print the arrangement, surface, scale and guides are kept for the next one.</summary>
    public void Change( Func<PrintPreviewView, PrintPreviewPlan, PrintPreviewView> change )
    {
        ArgumentNullException.ThrowIfNull( change );
        var plan = Plan ?? NoPrint;
        var changed = plan.Normalize( change( View, plan ) );
        if ( changed == View )
            return;

        var relaid = changed.Surface != View.Surface || changed.Compare != View.Compare;
        var sameUnits = changed with
        {
            Zoom = View.Zoom,
            ZoomPercent = View.ZoomPercent,
            Changes = View.Changes
        } == View;
        var moved = changed.Page != View.Page;
        var listed = changed.Changes != View.Changes;
        View = changed;
        if ( moved )
        {
            PageRequested?.Invoke( Artifacts?.PositionAt( View.Page ) );
        }
        if ( Plan is null )
        {
            ViewChanged?.Invoke();
            return;
        }

        if ( sameUnits && _halves.Count > 0 )
        {
            // Only the scale changed, or the list below: the shown units keep their images until sharper ones arrive.
            ShowChanges();
            if ( listed )
            {
                // The list takes room from the units, and the status names the scale they then fit at.
                UpdateLayout();
            }

            ScaleStage();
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
        _beforeImages.Dispose();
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

    /// <summary>Shows the view: the thumbnails of its surface, which are made again when they show or mark something else, the group it stands in and the status.</summary>
    private void ShowView( bool thumbnailsChanged )
    {
        var ( artifacts, plan ) = ( Artifacts!, Plan! );
        var pdf = artifacts.Pdf( View.Surface );
        if ( _images.Bind( pdf ) || thumbnailsChanged )
        {
            ListThumbnails( artifacts, plan );
        }

        ClearStage();
        if ( pdf.IsDefaultOrEmpty || plan.UnitCount( View.Surface ) == 0 )
        {
            ShowText( View.Surface == PrintPreviewSurface.Sheets && !artifacts.Sheets.Problems.IsEmpty ? PrintProblemText.Of( artifacts ) : PrintSetupText.PrintPreviewNoPages );
        }
        else
        {
            _message.IsVisible = false;
            _viewport.IsVisible = true;
            FillStage( artifacts, plan );
            SelectThumbnail();
        }

        ShowChanges();
        ShowStatus();
        ViewChanged?.Invoke();
    }

    /// <summary>Lists the units of the view's surface anew. Every image asked for so far belongs to the list before it.</summary>
    private void ListThumbnails( PrintArtifacts artifacts, PrintPreviewPlan plan )
    {
        var written = SelectedPart( artifacts );
        _generation ++;
        _showing = true;
        _thumbnails.ItemsSource = artifacts.Pdf( View.Surface ).IsDefaultOrEmpty
            ? null
            : Enumerable.Range( 0, plan.UnitCount( View.Surface ) )
                .Select( unit => Listed( unit, written is null or { Problem: not null } || written.Units.BinarySearch( unit ) >= 0 ) )
                .ToArray();
        _showing = false;
        return;

        Thumbnail Listed( int unit, bool isWritten )
        {
            var name = UnitName( artifacts, unit );
            return new( unit, isWritten ? name : ControlsText.Format( PrintSetupText.PrintPreviewUnitNotWritten, name ), Differs( artifacts, unit ), isWritten );
        }
    }

    private void SelectThumbnail()
    {
        _showing = true;
        _thumbnails.SelectedIndex = View.Unit;
        _thumbnails.ScrollIntoView( View.Unit );
        _showing = false;
    }

    /// <summary>The units of the pages the profile names; null while the output writes the whole print or the page shown, and while the shown pages are only a part of the print.</summary>
    private PrintOutputPart? SelectedPart( PrintArtifacts artifacts ) => PartialPreview || Range.Pages != PrintOutputPages.Selected ? null : Range.Of( artifacts, View );

    /// <summary>The list of changes under its heading, with a button that hides it as its ribbon command does.</summary>
    private DockPanel ChangesSection()
    {
        Changes.ChangeSelected += change =>
        {
            if ( Artifacts?.PageFor( change.Place ) is { } page )
            {
                Change( ( view, plan ) => plan.GoToPage( view, page ) );
            }
        };
        Changes.ChangeOpened += change => SourceRequested?.Invoke( change );
        var close = PrintSettingsPanel.IconButton( "close", ControlsText.CloseDialog );
        close.Click += ( _, _ ) => Change( ( view, _ ) => view with
        {
            Changes = false
        } );
        var note = ChromeText( PrintSetupText.PrintChangesOutputOnly, StudioClasses.Muted );
        var heading = new Grid
        {
            ColumnDefinitions = new( "Auto,*,Auto" ),
            ColumnSpacing = StudioLayout.Number( "PrintChanges.ColumnGap" )
        };
        Place( heading, _changesHeading, 0, 0 );
        Place( heading, note, 0, 1 );
        Place( heading, close, 0, 2 );
        return new()
        {
            Name = "PrintChanges",
            IsVisible = false,
            Children = { Docked( heading, Dock.Top ), Changes }
        };
    }

    /// <summary>Lists what preparing the shown print changed, while the view asks for it and there is a print.</summary>
    private void ShowChanges()
    {
        _changesSection.IsVisible = View.Changes && Artifacts is not null;
        if ( !_changesSection.IsVisible )
            return;
        Changes.Show( Artifacts!, PartialPreview );
        _changesHeading.Text = PartialPreview
            ? PrintSetupText.PrintChangesTitle
            : ControlsText.Format( ControlsText.TwoPartDetail, PrintSetupText.PrintChangesTitle, Artifacts!.PreparationChanges.Length );
    }

    private void ClearStage()
    {
        foreach ( var half in _halves )
        {
            half.Dispose();
        }

        _halves.Clear();
        _stage.Children.Clear();
        _stage.ColumnDefinitions.Clear();
        _loads.RemoveAll( load => load.IsCompleted );
    }

    /// <summary>
    /// Places the units of the group the view stands in: beside each other, or as the rows of a grid. Comparing, the same
    /// places of the print compared with stand first, each print under its caption.
    /// </summary>
    private void FillStage( PrintArtifacts artifacts, PrintPreviewPlan plan )
    {
        var spread = plan.Spreads( View.Arrangement, View.Surface )[ plan.SpreadIndex( View ) ];
        _stage.ColumnSpacing = Comparing ? StudioLayout.Number( "PrintPreview.CompareGap" ) : 0;
        if ( Comparing )
        {
            var before = Before!;
            _beforeImages.Bind( before.Artifacts.Pdf( View.Surface ) );
            AddHalf( new( before.Artifacts, before.Profile, _beforeImages, StageGrid(), HalfCaption( before.Caption, true ), true ), spread );
            AddHalf( new( artifacts, _profile!, _images, StageGrid(), HalfCaption( PrintSetupText.PrintCompareAfter, false ), false ), spread );
        }
        else
        {
            AddHalf( new( artifacts, _profile!, _images, StageGrid(), null, false ), spread );
        }

        ScaleStage();
    }

    /// <summary>The caption over one of the compared prints, in the colors of the frames below it.</summary>
    private static TextBlock HalfCaption( string text, bool before )
    {
        var ( ink, ground ) = PrintPreviewUnit.ChangeColors( before );
        var caption = Text( text, StudioClasses.Muted );
        caption.HorizontalAlignment = HorizontalAlignment.Left;
        caption.Padding = StudioLayout.Metric<Thickness>( "PrintPreview.CaptionInset" );
        caption.Bind( TextBlock.ForegroundProperty, caption.GetResourceObservable( ink ) );
        caption.Bind( TextBlock.BackgroundProperty, caption.GetResourceObservable( ground ) );
        return caption;
    }

    private Grid StageGrid()
    {
        var gap = View.Arrangement == PrintPreviewArrangement.Multiple ? StudioLayout.Number( "PrintPreview.UnitGap" ) : 0;
        return new()
        {
            ColumnSpacing = gap,
            RowSpacing = gap
        };
    }

    /// <summary>Places the units of one print in the places of the spread; a place its print has no unit for stays empty and says so.</summary>
    private void AddHalf( StageHalf half, PrintPreviewSpread spread )
    {
        var columns = Columns( spread.Units.Length );
        for ( var column = 0; column < columns; column ++ )
        {
            half.Units.ColumnDefinitions.Add( new( GridLength.Auto ) );
        }

        for ( var row = 0; row < ( spread.Units.Length + columns - 1 ) / columns; row ++ )
        {
            half.Units.RowDefinitions.Add( new( GridLength.Auto ) );
        }

        var count = UnitCount( half.Artifacts );
        for ( var place = 0; place < spread.Units.Length; place ++ )
        {
            if ( spread.Units[ place ] is not { } unit )
                continue;

            var present = unit < count;
            var shown = new PrintPreviewUnit( unit, present ? Guides( half.Artifacts, half.Profile, unit ) : [], View.Guides );
            if ( present && Differs( half.Artifacts, unit ) )
            {
                shown.MarkDifferent( half.Before );
            }

            var name = present ? UnitName( half.Artifacts, unit ) : PrintSetupText.PrintCompareNoUnit;
            AutomationProperties.SetName( shown, half.Before ? ControlsText.Format( PrintSetupText.PrintCompareBeforeUnit, name ) : name );
            shown.PointerPressed += ( _, _ ) => Change( ( view, way ) => way.Go( view, unit ) );
            Place( half.Units, shown, place / columns, place % columns );
        }

        var content = new StackPanel
        {
            Spacing = StudioLayout.Number( "PrintPreview.UnitGap" )
        };
        if ( half.Caption is { } caption )
        {
            content.Children.Add( caption );
        }

        content.Children.Add( half.Units );
        _stage.ColumnDefinitions.Add( new( GridLength.Auto ) );
        Place( _stage, content, 0, _halves.Count );
        _halves.Add( half );
    }

    /// <summary>The units of a print on the view's surface; a surface without a PDF has none.</summary>
    private int UnitCount( PrintArtifacts artifacts ) =>
        artifacts.Pdf( View.Surface ).IsDefaultOrEmpty ? 0 : View.Surface == PrintPreviewSurface.Sheets ? artifacts.Sheets.Sides.Length : artifacts.PageCount;

    private int Columns( int units ) => View.Arrangement == PrintPreviewArrangement.Multiple ? Math.Min( units, PrintPreviewPlan.MultipleColumns ) : units;

    /// <summary>
    /// Gives every shown unit its size at the view's scale, one scale for both prints; a fitted group is measured against
    /// the viewport as it is now. A scale beyond the preview's resolution asks for sharper images.
    /// </summary>
    private void ScaleStage()
    {
        if ( Artifacts is null || _halves.Count == 0 )
            return;

        var grid = _halves[ 0 ].Units;
        var ( columns, rows ) = ( grid.ColumnDefinitions.Count, grid.RowDefinitions.Count );
        var inset = 2 * StudioLayout.Number( "PrintPreview.FitInset" );
        var captions = _halves.Max( half => half.Caption is { } caption ? Measured( caption ) + StudioLayout.Number( "PrintPreview.UnitGap" ) : 0 );
        ShownPercent = PrintPreviewScale.Percent( View,
            _halves.Sum( half => half.Artifacts.UnitSize( View.Surface ).Width * columns ),
            _halves.Max( half => half.Artifacts.UnitSize( View.Surface ).Height ) * rows,
            _viewport.Bounds.Width - inset - _halves.Count * grid.ColumnSpacing * ( columns - 1 ) - _stage.ColumnSpacing * ( _halves.Count - 1 ),
            _viewport.Bounds.Height - inset - grid.RowSpacing * ( rows - 1 ) - captions,
            _options.DisplayCalibration );
        var pixelsPerPoint = PrintPreviewScale.PixelsPerPointAt( ShownPercent, _options.DisplayCalibration );
        var renderScaling = TopLevel.GetTopLevel( this )?.RenderScaling ?? 1;
        foreach ( var half in _halves )
        {
            var unit = half.Artifacts.UnitSize( View.Surface );
            foreach ( var shown in half.Shown )
            {
                shown.Scale( unit, pixelsPerPoint );
            }

            // The empty place of a spread keeps the width of a page, so the page beside it stands on its own side of the spine (#618).
            foreach ( var column in half.Units.ColumnDefinitions )
            {
                column.MinWidth = unit.Width * pixelsPerPoint;
            }

            var dpi = PrintPreviewScale.RasterDpi( pixelsPerPoint, renderScaling, _options.PreviewDpi, _options.MaximumZoomDpi, unit.Width, unit.Height );
            if ( dpi == half.Dpi )
                continue;
            half.Dpi = dpi;
            LoadHalf( half );
        }

        ShowStatus();
        return;

        static double Measured( TextBlock caption )
        {
            caption.Measure( Size.Infinity );
            return caption.DesiredSize.Height;
        }
    }

    /// <summary>Asks for the images of a print's units at the resolution of the scale; each keeps its image until the new one arrives.</summary>
    private void LoadHalf( StageHalf half )
    {
        var count = UnitCount( half.Artifacts );
        _loads.Add( half.Loading.RunAsync( work => Task.WhenAll( half.Shown
            .Where( unit => unit.Unit < count )
            .Select( shown => LoadAsync( half.Images, shown.Unit, half.Dpi, bitmap => shown.Image = bitmap, work.Token ) ) ) ) );
    }

    /// <summary>Zooms by the stated steps from the scale shown now, while Control is held.</summary>
    private void ZoomByWheel( object? sender, PointerWheelEventArgs wheel )
    {
        if ( !wheel.KeyModifiers.HasFlag( KeyModifiers.Control ) || wheel.Delta.Y == 0 || Plan is null )
            return;

        wheel.Handled = true;
        var percent = PrintPreviewScale.Step( ShownPercent, wheel.Delta.Y > 0 );
        Change( ( view, _ ) => view with
        {
            Zoom = PrintPreviewZoom.Custom,
            ZoomPercent = percent
        } );
    }

    private ImmutableArray<PrintGuide> Guides( PrintArtifacts artifacts, PrintProfile profile, int unit )
    {
        if ( View.Surface == PrintPreviewSurface.Pages )
        {
            var page = PrintPreviewGuides.ForPage( artifacts, profile, unit );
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
        ? PrintPreviewGuides.ForPage( artifacts, _profile!, unit ).Problems
        : PrintPreviewGuides.ForSide( artifacts.Sheets, unit, artifacts.PageWidthMicrometers, artifacts.PageHeightMicrometers ).Problems;

    /// <summary>What a unit is called where it is shown: its place in the print and, comparing, that it differs.</summary>
    private string UnitName( PrintArtifacts artifacts, int unit )
    {
        var place = UnitPlace( artifacts, unit );
        return Differs( artifacts, unit ) ? ControlsText.Format( PrintSetupText.PrintCompareUnitDiffers, place ) : place;
    }

    private string UnitPlace( PrintArtifacts artifacts, int unit )
    {
        if ( View.Surface == PrintPreviewSurface.Pages )
            return ControlsText.Format( PrintSetupText.PrintPreviewPageOf, unit + 1, artifacts.PageCount );
        var side = artifacts.Sheets.Sides[ unit ];
        return ControlsText.Format( PrintSetupText.PrintPreviewSideOf, side.Sheet + 1, artifacts.Sheets.SheetCount, side.Back ? PrintSetupText.PrintPreviewBack : PrintSetupText.PrintPreviewFront );
    }

    /// <summary>Says where the view stands and at what scale, and names what cannot be printed as stated; nothing is hidden or clamped.</summary>
    private void ShowStatus()
    {
        if ( Artifacts is not { } artifacts || Plan is not { } plan || plan.UnitCount( View.Surface ) == 0 || artifacts.Pdf( View.Surface ).IsDefaultOrEmpty )
        {
            _status.Text = Stale ? PrintSetupText.PrintPreviewUpdating : "";
            Say( _sheets, [] );
            Say( _problems, [] );
            return;
        }

        if ( PartialPreview )
        {
            _status.Text = PrintSetupText.PrintPreviewPartial;
            Say( _sheets, [] );
            Say( _problems, [] );
            return;
        }

        var place = UnitPlace( artifacts, View.Unit );
        var scale = ControlsText.Format( PrintSetupText.PrintPreviewScale, ShownPercent );
        _status.Text = string.Join( " · ", new[]
        {
            place, scale, OutputStatus( artifacts ), ComparisonStatus(), ChangesStatus( artifacts ), Stale ? PrintSetupText.PrintPreviewUpdating : null
        }.OfType<string>() );
        Say( _sheets, View.Surface == PrintPreviewSurface.Sheets ? PrintProblemText.SheetFacts( artifacts ) : [] );

        List<string> problems =
        [
            .. ShownUnits.SelectMany( unit => GuideProblems( artifacts, unit.Unit ) )
                .Distinct()
                .Select( PrintProblemText.Of )
        ];

        if ( SelectedPart( artifacts ) is { } part && ( part.Problem ?? part.PastEnd ) is { } unwritten )
        {
            problems.Add( unwritten );
        }

        if ( View.Compare && BeforeNote is { } note )
        {
            problems.Add( note );
        }

        if ( View.Surface == PrintPreviewSurface.Pages && !artifacts.Sheets.Problems.IsEmpty )
        {
            problems.Add( PrintProblemText.SheetNote( artifacts ) );
        }

        if ( View.Zoom == PrintPreviewZoom.ActualSize )
        {
            problems.Add( PrintSetupText.PrintPreviewActualSizeNote );
        }

        if ( !artifacts.Findings.IsEmpty )
        {
            problems.Add( ControlsText.Format( PrintSetupText.PrintPreviewFindings, artifacts.Findings.Length ) );
        }

        Say( _problems, problems );
        ToolTip.SetTip( _problems, artifacts.Findings.IsEmpty ? null : string.Join( Environment.NewLine, artifacts.Findings ) );
    }

    /// <summary>Shows the sentences on a line of the footer, which takes no room while there is nothing to say.</summary>
    private static void Say( TextBlock line, IEnumerable<string> sentences )
    {
        line.Text = string.Join( " ", sentences );
        line.IsVisible = line.Text.Length > 0;
    }

    /// <summary>What an output writes where it does not write the whole print: the page or the sheet shown, or the named ones; null where nothing can be written.</summary>
    private string? OutputStatus( PrintArtifacts artifacts )
    {
        var sheets = View.Surface == PrintPreviewSurface.Sheets;
        return Range.Pages switch
        {
            PrintOutputPages.Current => sheets ? PrintSetupText.PrintPreviewWritesShownSheet : PrintSetupText.PrintPreviewWritesShownPage,
            PrintOutputPages.Selected when Range.Of( artifacts, View ) is { Problem: null } part =>
                ControlsText.Format( sheets ? PrintSetupText.PrintPreviewWritesSheets : PrintSetupText.PrintPreviewWritesPages, part.Numbers ),
            _ => null
        };
    }

    /// <summary>What the comparison finds: how many pages differ in all, and whether the units shown differ; null while the view does not compare.</summary>
    private string? ComparisonStatus()
    {
        if ( !Comparing )
            return null;

        var pages = Before!.Pages;
        var all = pages.Same ? PrintSetupText.PrintCompareSame : ControlsText.Format( PrintSetupText.PrintCompareDiffers, pages.ChangedPages.Length, Math.Max( pages.BeforePageCount, pages.AfterPageCount ) );
        return string.Join( " · ", all, ShownUnits.Any( unit => unit.Differs ) ? PrintSetupText.PrintCompareShownDiffer : PrintSetupText.PrintCompareShownSame );
    }

    /// <summary>How many blocks of the book preparing the print changed, whether or not they are listed; null where it changed none.</summary>
    private static string? ChangesStatus( PrintArtifacts artifacts ) =>
        artifacts.PreparationChanges.IsEmpty ? null : ControlsText.Format( PrintSetupText.PrintChangesCount, artifacts.PreparationChanges.Length );

    /// <summary>Whether a unit of one of the compared prints holds a page that the other print has otherwise or not at all; false while the view does not compare.</summary>
    private bool Differs( PrintArtifacts artifacts, int unit ) => Comparing
        && ( View.Surface == PrintPreviewSurface.Sheets ? Before!.Pages.Differs( artifacts.Sheets.Sides[ unit ] ) : Before!.Pages.Differs( unit ) );

    private Border ThumbnailRow( Thumbnail thumbnail )
    {
        Image image = new();
        // The image gives the paper its size, so its edge is not to be seen before it.
        Border paper = new()
        {
            Child = image,
            Opacity = 0
        };
        var frame = new Thickness( StudioLayout.Number( "PrintPreview.ChangeFrame" ) );
        var row = new Border
        {
            // Without ink the frame only keeps the rows where they are when a comparison starts or ends.
            BorderThickness = frame,
            Padding = frame,
            Child = new StackPanel
            {
                Children =
                {
                    new Panel
                    {
                        Classes = { StudioClasses.PrintPreviewThumbnail },
                        Children = { paper }
                    },
                    Text( ( thumbnail.Unit + 1 ).ToString( CultureInfo.CurrentCulture ), StudioClasses.Muted )
                }
            }
        };
        if ( thumbnail.Differs )
        {
            row.Bind( BorderBrushProperty, row.GetResourceObservable( PrintPreviewUnit.ChangeColors( false ).Ink ) );
        }

        LatestOperation loading = new();
        var generation = _generation;

        row.AttachedToVisualTree += ( _, _ ) =>
        {
            _loads.RemoveAll( load => load.IsCompleted );
            _loads.Add( loading.RunAsync( work => LoadAsync( _images, thumbnail.Unit, _options.PreviewDpi, ShowThumbnail, work.Token ) ) );
        };
        row.DetachedFromVisualTree += ( _, _ ) =>
        {
            loading.Cancel();
            ( image.Source as IDisposable )?.Dispose();
            image.Source = null;
        };
        return row;

        void ShowThumbnail( Bitmap bitmap )
        {
            if ( generation != _generation )
            {
                bitmap.Dispose();
                return;
            }

            ( image.Source as IDisposable )?.Dispose();
            image.Source = bitmap;
            paper.Opacity = thumbnail.Written ? 1 : StudioLayout.Number( "PrintPreview.NotWrittenOpacity" );
        }
    }

    /// <summary>Renders one unit of a bound PDF at a resolution on a worker and hands its image over, unless it is no longer wanted by then.</summary>
    private async Task LoadAsync( PrintPreviewImages images, int unit, int dpi, Action<Bitmap> show, CancellationToken ct )
    {
        try
        {
            var png = await images.GetAsync( unit + 1, dpi, ct );
            var bitmap = await Task.Run( () => PdfDisplayBitmap.Create( png, false ), ct );
            if ( ct.IsCancellationRequested || _disposed )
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
