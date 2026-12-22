using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;
using TextSegment = AvaloniaEdit.Document.TextSegment;

namespace Vipl.BookProof.SourceEditing;

/// <summary>
/// Shows a draft's findings in a Code editor: a wavy underline under each exact range, a severity dot in the gutter and the message
/// on hover. Findings are recomputed after typing pauses, off the UI thread, and are shown only while the editor still holds the draft
/// they were computed for; older results are dropped.
/// </summary>
public sealed class SourceDiagnosticMarkers : IBackgroundRenderer, IDisposable
{
    /// <summary>Height of one wave of the underline and the width of its half period, in device-independent pixels.</summary>
    private const double WaveHeight = 2;
    private const double WaveStep = 3;

    /// <summary>Width an empty range, such as one at the end of the file, is drawn with.</summary>
    private const double EmptyRangeWidth = 6;

    private readonly Control _themeHost;
    private readonly TextEditor _editor;
    private readonly Func<( SourceLintRequest Request, Book? Book )?> _capture;
    private readonly Action _updated;
    private readonly DispatcherTimer _timer;
    // Session: kept, it ends with its editor, which the replacement detaches.
    private readonly LatestOperation _work = new();
    private readonly DiagnosticMargin _margin;
    private bool _disposed;

    public SourceFindings? Findings { get; private set; }

    private Task AnalysisTask { get; set; } = Task.CompletedTask;

    /// <summary>Underlines drawn by the last render, for the visual checks.</summary>
    public int UnderlinesDrawn { get; private set; }

    /// <summary>The findings that still describe the editor's text.</summary>
    public ImmutableArray<SourceDiagnostic> Current => Findings is { } findings && findings.Draft == _editor.Text ? findings.Items : [];

    public KnownLayer Layer => KnownLayer.Selection;

    /// <param name="themeHost">The control whose theme variant picks the marker colors.</param>
    /// <param name="editor">The Code editor that shows the markers.</param>
    /// <param name="capture">The current draft and its book, read on the UI thread; null while the editor no longer shows its buffer.</param>
    /// <param name="updated">Called on the UI thread after new findings are shown.</param>
    /// <param name="delay">The pause after typing before the draft is analyzed again.</param>
    public SourceDiagnosticMarkers( Control themeHost, TextEditor editor, Func<( SourceLintRequest Request, Book? Book )?> capture, Action updated, TimeSpan delay )
    {
        ( _themeHost, _editor, _capture, _updated ) = ( themeHost, editor, capture, updated );
        _timer = new()
        {
            Interval = delay
        };
        _timer.Tick += Tick;
        _margin = new( this );
        editor.TextArea.LeftMargins.Insert( 0, _margin );
        editor.TextArea.TextView.BackgroundRenderers.Add( this );
        editor.TextChanged += Changed;
        editor.TextArea.TextView.PointerMoved += Hover;
        themeHost.ActualThemeVariantChanged += ThemeChanged;
        _ = UpdateNow();
    }

    /// <summary>Analyzes the current draft at once, as after a pause in typing.</summary>
    public Task UpdateNow()
    {
        _timer.Stop();
        AnalysisTask = AnalyzeAsync();
        return AnalysisTask;
    }

    private void Changed( object? sender, EventArgs args )
    {
        _work.Cancel();
        _timer.Stop();
        _timer.Start();
        Invalidate();
    }

    private void Tick( object? sender, EventArgs args ) => _ = UpdateNow();

    private async Task AnalyzeAsync()
    {
        if ( _disposed || _capture() is not { } input )
            return;
        using var operation = _work.Begin();
        try
        {
            var findings = await Task.Run( () => SourceLint.Analyze( input.Request, input.Book, operation.Token ), operation.Token );
            if ( _disposed || !operation.IsCurrent || findings.Draft != _editor.Text )
                return;
            Findings = findings;
            Invalidate();
            _updated();
        }
        catch ( OperationCanceledException ) when ( operation.Token.IsCancellationRequested )
        {
        }
    }

    private void ThemeChanged( object? sender, EventArgs args ) => Invalidate();

    private void Invalidate()
    {
        if ( _disposed )
            return;
        _editor.TextArea.TextView.InvalidateLayer( Layer );
        _margin.InvalidateVisual();
    }

    private IBrush Brush( SourceDiagnosticSeverity severity ) =>
        _themeHost.FindResource( _themeHost.ActualThemeVariant, severity == SourceDiagnosticSeverity.Error ? "Studio.Danger" : "Studio.Warning" ) as IBrush ?? Brushes.Red;

    public void Draw( TextView textView, DrawingContext drawingContext )
    {
        var length = _editor.Document.TextLength;
        UnderlinesDrawn = 0;
        foreach ( var finding in Current )
        {
            var start = Math.Min( finding.Offset, length );
            var segment = new TextSegment
            {
                StartOffset = start,
                Length = Math.Min( finding.Length, length - start )
            };
            var pen = new Pen( Brush( finding.Severity ) );
            var rectangles = segment.Length == 0 ? EmptyRange( textView, start ) : BackgroundGeometryBuilder.GetRectsForSegment( textView, segment );
            foreach ( var rectangle in rectangles )
            {
                Wave( drawingContext, pen, rectangle.Left, rectangle.Right, rectangle.Bottom - 1 );
                UnderlinesDrawn ++;
            }
        }
    }

    private static IEnumerable<Rect> EmptyRange( TextView textView, int offset )
    {
        var position = textView.GetVisualPosition( new TextViewPosition( textView.Document.GetLocation( offset ) ), VisualYPosition.LineBottom ) - textView.ScrollOffset;
        return double.IsNaN( position.X ) ? [] : [ new Rect( position.X, position.Y - 1, EmptyRangeWidth, 1 ) ];
    }

    private static void Wave( DrawingContext context, IPen pen, double left, double right, double baseline )
    {
        right = Math.Max( right, left + EmptyRangeWidth );
        var geometry = new StreamGeometry();
        using ( var figure = geometry.Open() )
        {
            figure.BeginFigure( new( left, baseline ), false );
            var up = true;
            for ( var x = left + WaveStep; x <= right + WaveStep; x += WaveStep )
            {
                figure.LineTo( new( x, baseline - ( up ? WaveHeight : 0 ) ) );
                up = !up;
            }

            figure.EndFigure( false );
        }

        context.DrawGeometry( null, pen, geometry );
    }

    /// <summary>The messages of the findings at the pointer, as the editor's tooltip.</summary>
    private void Hover( object? sender, PointerEventArgs args )
    {
        var textView = _editor.TextArea.TextView;
        var position = textView.GetPositionFloor( args.GetPosition( textView ) + textView.ScrollOffset );
        var offset = position is { } at ? _editor.Document.GetOffset( at.Location ) : - 1;
        var messages = Current
            .Where( finding => offset >= finding.Offset && offset <= finding.Offset + Math.Max( 1, finding.Length ) )
            .Select( Describe )
            .ToArray();
        ToolTip.SetTip( textView, messages.Length == 0 ? null : string.Join( Environment.NewLine, messages ) );
    }

    public static string Describe( SourceDiagnostic finding ) =>
        ControlsText.Format( SourceEditingText.SourceFindingTooltip, finding.Severity == SourceDiagnosticSeverity.Error ? ControlsText.AccessibilityError : ControlsText.AccessibilityWarning, finding.Rule, finding.Message );

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _work.Dispose();
        _timer.Stop();
        _timer.Tick -= Tick;
        _editor.TextChanged -= Changed;
        _editor.TextArea.TextView.PointerMoved -= Hover;
        _editor.TextArea.TextView.BackgroundRenderers.Remove( this );
        _editor.TextArea.LeftMargins.Remove( _margin );
        _themeHost.ActualThemeVariantChanged -= ThemeChanged;
    }

    /// <summary>A dot beside each line that holds a finding, in the color of its most severe one.</summary>
    private sealed class DiagnosticMargin( SourceDiagnosticMarkers owner ) : AbstractMargin
    {
        /// <summary>Width of the margin and diameter of its dot.</summary>
        private const double MarginWidth = 10;
        private const double DotSize = 6;

        protected override Size MeasureOverride( Size availableSize ) => new( MarginWidth, 0 );

        public override void Render( DrawingContext context )
        {
            var textView = TextView;
            if ( textView is null || !textView.VisualLinesValid )
                return;
            var lines = owner.Current
                .GroupBy( finding => owner._editor.Document.GetLineByOffset( Math.Min( finding.Offset, owner._editor.Document.TextLength ) ).LineNumber )
                .ToDictionary( group => group.Key, group => group.Min( finding => finding.Severity ) );
            foreach ( var line in textView.VisualLines )
            {
                if ( !lines.TryGetValue( line.FirstDocumentLine.LineNumber, out var severity ) )
                    continue;
                var top = line.VisualTop - textView.ScrollOffset.Y + ( line.Height - DotSize ) / 2;
                context.DrawEllipse( owner.Brush( severity ), null, new Rect( ( MarginWidth - DotSize ) / 2, top, DotSize, DotSize ) );
            }
        }
    }
}
